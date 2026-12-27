using Handshakes.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Handshakes.Api.Sample;

/// <summary>Made-up people and links. The names and links are the same on every computer, the IDs are not.</summary>
public static class SampleData
{
    public const string Setting = "Handshakes:SampleData";

    private static readonly string[] FirstNames =
        ("Zofia Hanna Maja Lena Ola Iga Ewa Nela Pola Ada Jan Adam Piotr Marek Igor Leon Filip Olek Tymon Kuba " +
         "Amir Noor Mei Kenji Aiko Diego Lucia Mateo Ines Hugo Freya Lars Nils Astrid Omar Layla Priya Arjun Chidi " +
         "Amara Sean Maeve Theo Clara Otto Greta Yara Tariq Ravi Ida").Split(' ');

    private static readonly string[] SurnameStarts =
        "Łódz Świt Żuraw Brzask Kwiat Mgieł Dąbr Sosn Wierzb Jarz Falk Morr Tand Velm Quill Harb Osk Rund Pell Zor".Split(' ');

    private static readonly string[] SurnameEnds = "ewicz omir enko ström ard ini oux ell ova ak".Split(' ');

    /// <summary>Fills an empty database. Does nothing if it has people, or had sample data before that was deleted.</summary>
    public static async Task AddAsync(HandshakesDb db, int people = 10_000, CancellationToken cancel = default)
    {
        if (await db.People.AnyAsync(cancel) || await db.Sources.AnyAsync(s => s.Kind == SourceKind.Sample, cancel))
        {
            return;
        }

        var now = DateTime.UtcNow;
        var owner = await db.Contributors.SingleAsync(cancel);
        var source = new Source { Name = "Sample data", Kind = SourceKind.Sample, CreatedAt = now };
        var everyone = Enumerable.Range(0, people).Select(i => new Person
        {
            Name = NameOf(i),
            SourceId = source.Id,
            AddedById = owner.Id,
            CreatedAt = now,
            UpdatedAt = now,
        }).ToList();

        db.Sources.Add(source);
        db.People.AddRange(everyone);
        db.Links.AddRange(Pairs(people).Select(p =>
            Link.Between(everyone[p.One].Id, everyone[p.Other].Id, p.Kind, source.Id, owner.Id, now)));
        await db.SaveChangesAsync(cancel);
    }

    private static string NameOf(int i)
    {
        var surname = i / FirstNames.Length;
        return $"{FirstNames[i % FirstNames.Length]} " +
               SurnameStarts[surname % SurnameStarts.Length] +
               SurnameEnds[surname / SurnameStarts.Length % SurnameEnds.Length];
    }

    /// <summary>
    /// About five links per person, mostly between neighbours in the list, so that all orbits have people on them.
    /// The last twentieth form short chains, which gives a distant orbit and some people without any path.
    /// </summary>
    private static IEnumerable<(int One, int Other, LinkKind Kind)> Pairs(int people)
    {
        var random = new Random(6);
        var seen = new HashSet<(int, int)>();
        var connected = people - people / 20;

        IEnumerable<(int, int, LinkKind)> Add(int one, int other)
        {
            var pair = (Math.Min(one, other), Math.Max(one, other));
            if (one != other && seen.Add(pair))
            {
                yield return (pair.Item1, pair.Item2, random.NextDouble() < 0.7 ? LinkKind.Handshake : LinkKind.Met);
            }
        }

        for (var i = 0; i < people * 5; i++)
        {
            var one = random.Next(connected);
            var other = random.NextDouble() < 0.93
                ? Math.Min(connected - 1, one + 1 + random.Next(24))
                : random.Next(connected);
            foreach (var pair in Add(one, other))
            {
                yield return pair;
            }
        }

        // Chains of ten. Every fourth chain hangs on to the rest, the others are on their own.
        for (var i = connected; i < people; i++)
        {
            var position = (i - connected) % 10;
            var chain = (i - connected) / 10;
            if (position > 0 || chain % 4 == 0)
            {
                foreach (var pair in Add(position > 0 ? i - 1 : random.Next(connected), i))
                {
                    yield return pair;
                }
            }
        }
    }
}
