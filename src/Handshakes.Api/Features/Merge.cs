using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Handshakes.Api.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Handshakes.Api.Features;

public record MergePerson(Guid Id, string Name, string? Description, Guid? PhotoId, int Links);

/// <summary>Somebody who is linked to both. Only one of the two links can stay.</summary>
/// <param name="Kind">The kind of the link that stays. The evidence of the other one moves to it.</param>
public record SharedPerson(Guid Id, string Name, LinkKind KeptKind, LinkKind RemovedKind, LinkKind Kind);

/// <summary>What merging two people will do.</summary>
/// <param name="MovedLinks">How many people are linked to the removed person only, and get linked to the kept one.</param>
/// <param name="Between">The link between the two, which is deleted with its evidence.</param>
/// <param name="Version">Changes with anything that the merge depends on. The merge must be asked for with the newest one.</param>
public record MergePreview(
    MergePerson Kept, MergePerson Removed, int MovedLinks, IReadOnlyList<SharedPerson> Shared, LinkDetails? Between, string Version);

/// <summary>
/// Merges two entries that are the same person. The rules are in docs/data-model-logical.md under "Merging two people".
/// Whatever is read here is not tracked, because deleting the removed person would make EF also delete tracked links
/// that have just moved.
/// </summary>
public class Merge
{
    private readonly HandshakesDb _db;
    private readonly List<(Guid Losing, Guid Staying)> _doubles;
    private readonly Guid? _between;
    private readonly int _linksAfter;
    private readonly int _evidenceAfter;

    private Merge(
        HandshakesDb db,
        MergePreview preview,
        bool isTwoContributors,
        List<(Guid Losing, Guid Staying)> doubles,
        Guid? between,
        int linksAfter,
        int evidenceAfter)
    {
        (_db, Preview, IsTwoContributors) = (db, preview, isTwoContributors);
        (_doubles, _between, _linksAfter, _evidenceAfter) = (doubles, between, linksAfter, evidenceAfter);
    }

    public MergePreview Preview { get; }

    /// <summary>Two contributors are two different people, so they must not be merged.</summary>
    public bool IsTwoContributors { get; }

    /// <summary>Reads what merging would do. Call this inside a transaction.</summary>
    /// <returns>Null if one of the two does not exist.</returns>
    public static async Task<Merge?> ReadAsync(HandshakesDb db, Guid keptId, Guid removedId, CancellationToken cancel)
    {
        var people = await db.People.Where(p => p.Id == keptId || p.Id == removedId)
            .Select(p => new
            {
                p.Id,
                p.Name,
                p.Description,
                PhotoId = db.Pictures.Where(i => i.PersonId == p.Id).Select(i => (Guid?)i.Id).FirstOrDefault(),
            })
            .ToDictionaryAsync(p => p.Id, cancel);
        if (people.Count != 2)
        {
            return null;
        }

        var ofBoth = db.Links.AsNoTracking().Where(l =>
            l.PersonAId == keptId || l.PersonBId == keptId || l.PersonAId == removedId || l.PersonBId == removedId);
        var links = await ofBoth.OrderBy(l => l.Id).ToListAsync(cancel);
        var evidence = await ofBoth.Join(db.Evidence, l => l.Id, e => e.LinkId, (l, e) => new { e.Id, e.LinkId })
            .OrderBy(e => e.Id).ToListAsync(cancel);
        var contributors = await db.Contributors.Where(c => c.PersonId == keptId || c.PersonId == removedId)
            .OrderBy(c => c.Id).Select(c => new { c.Id, c.PersonId }).ToListAsync(cancel);

        Dictionary<Guid, Link> LinksOf(Guid person, Guid except) => links
            .Where(l => l.PersonAId == person || l.PersonBId == person)
            .Select(l => (Other: l.PersonAId == person ? l.PersonBId : l.PersonAId, Link: l))
            .Where(l => l.Other != except)
            .ToDictionary(l => l.Other, l => l.Link);
        var ofKept = LinksOf(keptId, removedId);
        var ofRemoved = LinksOf(removedId, keptId);
        var between = links.SingleOrDefault(l =>
            (l.PersonAId == keptId && l.PersonBId == removedId) || (l.PersonAId == removedId && l.PersonBId == keptId));

        var sharedIds = ofRemoved.Keys.Where(ofKept.ContainsKey).ToList();
        var shared = await db.People.Where(p => sharedIds.Contains(p.Id))
            .OrderBy(p => p.SearchName).ThenBy(p => p.Id).Select(p => new { p.Id, p.Name }).ToListAsync(cancel);
        var doubles = shared.Select(p => StayingFirst(ofKept[p.Id], ofRemoved[p.Id])).ToList();

        MergePerson Describe(Guid id, int linkCount) =>
            new(id, people[id].Name, people[id].Description, people[id].PhotoId, linkCount);
        var extra = between is null ? 0 : 1;
        var preview = new MergePreview(
            Describe(keptId, ofKept.Count + extra),
            Describe(removedId, ofRemoved.Count + extra),
            ofRemoved.Count - shared.Count,
            [.. shared.Zip(doubles, (p, link) =>
                new SharedPerson(p.Id, p.Name, ofKept[p.Id].Kind, ofRemoved[p.Id].Kind, link.Staying.Kind))],
            between is null ? null : new LinkDetails(between.Kind, await EvidenceEndpoints.EvidenceOfAsync(db, between.Id, cancel)),
            "");
        var version = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new { preview, links, evidence, contributors })));

        return new Merge(
            db,
            preview with { Version = version },
            contributors.Count == 2,
            [.. doubles.Select(d => (d.Losing.Id, d.Staying.Id))],
            between?.Id,
            ofKept.Count + ofRemoved.Count - shared.Count,
            evidence.Count(e => e.LinkId != between?.Id));
    }

    /// <summary>
    /// The transaction for a preview. The usual one would wait for a running change, such as a merge that is making its backup.
    /// </summary>
    public static async Task<IAsyncDisposable> ReadOnlyAsync(HandshakesDb db, CancellationToken cancel)
    {
        await db.Database.OpenConnectionAsync(cancel);
        var transaction = ((SqliteConnection)db.Database.GetDbConnection()).BeginTransaction(IsolationLevel.Serializable, deferred: true);
        await db.Database.UseTransactionAsync(transaction, cancel);
        return transaction;
    }

    /// <summary>
    /// Merges. Does not save, because only <see cref="Graph.GraphStore.ChangeAsync"/> may do that: it commits when saving
    /// changes something, and that is the removal of the person at the end. From the first line on, a problem must be an
    /// exception, because a returned refusal would commit half a merge.
    /// </summary>
    public async Task ApplyAsync(string name, string? description, DateTime now, CancellationToken cancel)
    {
        var (kept, removed) = (Preview.Kept.Id, Preview.Removed.Id);
        // The database keeps IDs in upper case.
        var doubles = JsonSerializer.Serialize(
            _doubles.Select(d => new[] { $"{d.Losing:D}".ToUpperInvariant(), $"{d.Staying:D}".ToUpperInvariant() }));
        await _db.Database.ExecuteSqlAsync(
            $"""
            UPDATE Evidence SET LinkId = json_extract(double.value, '$[1]')
            FROM json_each({doubles}) AS double WHERE Evidence.LinkId = json_extract(double.value, '$[0]')
            """,
            cancel);
        await _db.Database.ExecuteSqlAsync(
            $"DELETE FROM Links WHERE Id IN (SELECT json_extract(value, '$[0]') FROM json_each({doubles}))", cancel);
        await _db.Links.Where(l => l.Id == _between).ExecuteDeleteAsync(cancel);
        await _db.Database.ExecuteSqlAsync(
            $"""
            UPDATE Links SET
                PersonAId = min({kept}, CASE PersonAId WHEN {removed} THEN PersonBId ELSE PersonAId END),
                PersonBId = max({kept}, CASE PersonAId WHEN {removed} THEN PersonBId ELSE PersonAId END)
            WHERE PersonAId = {removed} OR PersonBId = {removed}
            """,
            cancel);
        if (Preview.Kept.PhotoId is null)
        {
            await _db.Pictures.Where(p => p.PersonId == removed)
                .ExecuteUpdateAsync(set => set.SetProperty(p => p.PersonId, kept), cancel);
        }

        await _db.Contributors.Where(c => c.PersonId == removed)
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.PersonId, kept), cancel);
        await CheckAsync(kept, removed, cancel);

        var person = await _db.People.SingleAsync(p => p.Id == kept, cancel);
        (person.Name, person.Description, person.UpdatedAt) = (name, description, now);
        _db.People.Remove(await _db.People.SingleAsync(p => p.Id == removed, cancel));
    }

    /// <summary>
    /// Deleting the person also deletes everything that still points to them, so by now that may only be a photo.
    /// </summary>
    private async Task CheckAsync(Guid kept, Guid removed, CancellationToken cancel)
    {
        var links = _db.Links.Where(l => l.PersonAId == kept || l.PersonBId == kept);
        if (await _db.Links.AnyAsync(l => l.PersonAId == removed || l.PersonBId == removed, cancel)
            || await _db.Contributors.AnyAsync(c => c.PersonId == removed, cancel)
            || await links.CountAsync(cancel) != _linksAfter
            || await links.Join(_db.Evidence, l => l.Id, e => e.LinkId, (_, e) => e.Id).CountAsync(cancel) != _evidenceAfter)
        {
            throw new InvalidOperationException("The merge did not give the links and evidence that it should. Nothing was changed.");
        }
    }

    /// <summary>A handshake wins from "met". Otherwise the older link stays, and with equal dates the one with the lower ID.</summary>
    private static (Link Staying, Link Losing) StayingFirst(Link one, Link other)
    {
        var oneStays = one.Kind != other.Kind
            ? one.Kind == LinkKind.Handshake
            : (one.CreatedAt, one.Id).CompareTo((other.CreatedAt, other.Id)) < 0;
        return oneStays ? (one, other) : (other, one);
    }
}
