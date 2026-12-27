using Handshakes.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Handshakes.Api.Graph;

public readonly record struct Neighbour(int Person, LinkKind Kind);

/// <summary>
/// Everyone and all their links, kept in memory because reading links from the database one by one is slow.
/// It never changes: after an edit, a new one takes its place. A person is a number here, their place in the order of IDs.
/// </summary>
public class PeopleGraph
{
    private readonly Guid[] _ids;
    private readonly string[] _names;
    private readonly IReadOnlyDictionary<Guid, Guid> _photos;

    // The neighbours of person p are at _firstNeighbour[p] up to, but not including, _firstNeighbour[p + 1].
    private readonly int[] _firstNeighbour;
    private readonly Neighbour[] _neighbours;

    /// <param name="people">Everyone, in order of ID.</param>
    /// <param name="links">All links, at most one per pair.</param>
    /// <param name="owner">The person who is the contributor, if known.</param>
    /// <param name="photos">The ID of the photo of each person who has one.</param>
    public PeopleGraph(
        IReadOnlyList<(Guid Id, string Name)> people,
        IReadOnlyList<(Guid One, Guid Other, LinkKind Kind)> links,
        Guid? owner = null,
        IReadOnlyDictionary<Guid, Guid>? photos = null)
    {
        _photos = photos ?? new Dictionary<Guid, Guid>();
        _ids = people.Select(p => p.Id).ToArray();
        _names = people.Select(p => p.Name).ToArray();

        var pairs = links.Select(l => (One: PlaceOf(l.One), Other: PlaceOf(l.Other), l.Kind)).ToList();
        _firstNeighbour = new int[people.Count + 1];
        foreach (var (one, other, _) in pairs)
        {
            _firstNeighbour[one + 1]++;
            _firstNeighbour[other + 1]++;
        }

        for (var i = 1; i < _firstNeighbour.Length; i++)
        {
            _firstNeighbour[i] += _firstNeighbour[i - 1];
        }

        _neighbours = new Neighbour[pairs.Count * 2];
        var next = _firstNeighbour.ToArray();
        foreach (var (one, other, kind) in pairs)
        {
            _neighbours[next[one]++] = new Neighbour(other, kind);
            _neighbours[next[other]++] = new Neighbour(one, kind);
        }

        for (var p = 0; p < people.Count; p++)
        {
            _neighbours.AsSpan(_firstNeighbour[p].._firstNeighbour[p + 1]).Sort((a, b) => a.Person.CompareTo(b.Person));
        }

        DefaultMain = owner is { } id && Find(id) is { } place ? place : MostLinked();
    }

    public int Count => _ids.Length;

    public int LinkCount => _neighbours.Length / 2;

    /// <summary>
    /// The main person until another one is chosen: the owner, or else whoever has the most links. Null if there is nobody.
    /// </summary>
    public int? DefaultMain { get; }

    public Guid IdOf(int person) => _ids[person];

    public string NameOf(int person) => _names[person];

    public Guid? PhotoOf(int person) => _photos.TryGetValue(_ids[person], out var photo) ? photo : null;

    /// <summary>The linked people, in order of ID.</summary>
    public ReadOnlySpan<Neighbour> NeighboursOf(int person) =>
        _neighbours.AsSpan(_firstNeighbour[person].._firstNeighbour[person + 1]);

    public int? Find(Guid id)
    {
        var place = Array.BinarySearch(_ids, id);
        return place >= 0 ? place : null;
    }

    /// <summary>
    /// Reads the graph. Call this inside a transaction, so that a change between the queries cannot give links to unknown people.
    /// </summary>
    public static async Task<PeopleGraph> ReadAsync(HandshakesDb db, CancellationToken cancel = default)
    {
        var people = await db.People.OrderBy(p => p.Id).Select(p => new { p.Id, p.Name }).ToListAsync(cancel);
        var links = await db.Links.Select(l => new { l.PersonAId, l.PersonBId, l.Kind }).ToListAsync(cancel);
        var owner = await db.Contributors.OrderBy(c => c.Id).Select(c => c.PersonId).FirstOrDefaultAsync(cancel);
        var photos = await db.Pictures.Where(p => p.PersonId != null).Select(p => new { Person = p.PersonId!.Value, p.Id })
            .ToDictionaryAsync(p => p.Person, p => p.Id, cancel);
        return new PeopleGraph(
            [.. people.Select(p => (p.Id, p.Name))],
            [.. links.Select(l => (l.PersonAId, l.PersonBId, l.Kind))],
            owner,
            photos);
    }

    private int PlaceOf(Guid id) => Find(id) ?? throw new ArgumentException($"A link points to the unknown person {id}.");

    private int? MostLinked()
    {
        int? most = null;
        for (var p = 0; p < Count; p++)
        {
            if (most is null || NeighboursOf(p).Length > NeighboursOf(most.Value).Length)
            {
                most = p;
            }
        }

        return most;
    }
}
