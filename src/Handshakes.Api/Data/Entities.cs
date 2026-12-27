namespace Handshakes.Api.Data;

// IDs are UUIDs of version 7. They begin with the current time, so new rows go to the end of the index
// instead of random places in it. The rest is random, so IDs stay unique without asking the database.

public enum LinkKind { Handshake, Met }

public enum SourceKind { Manual, Sample, Import }

/// <summary>Where data came from.</summary>
public class Source
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required string Name { get; set; }
    public required SourceKind Kind { get; init; }
    public required DateTime CreatedAt { get; init; }
}

/// <summary>Someone who adds data to the app. This is not a login.</summary>
public class Contributor
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required string DisplayName { get; set; }

    /// <summary>Which person in the graph this contributor is, if known.</summary>
    public Guid? PersonId { get; set; }
    public required DateTime CreatedAt { get; init; }
}

public class Person
{
    private string _name = "";

    public Guid Id { get; init; } = Guid.CreateVersion7();

    public required string Name
    {
        get => _name;
        set
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException("A person needs a name.", nameof(value));
            }

            _name = value.Trim();
            SearchName = Data.SearchName.From(_name);
        }
    }

    /// <summary>The name in lower case without accents. Always follows <see cref="Name"/>.</summary>
    public string SearchName { get; private set; } = "";
    public string? Description { get; set; }
    public required Guid SourceId { get; init; }
    public required Guid AddedById { get; init; }
    public required DateTime CreatedAt { get; init; }
    public required DateTime UpdatedAt { get; set; }
}

/// <summary>A connection between two different people. It has no direction, so the pair is kept in a fixed order.</summary>
public class Link
{
    private Link() { }

    public Guid Id { get; private init; } = Guid.CreateVersion7();
    public Guid PersonAId { get; private init; }
    public Guid PersonBId { get; private init; }
    public LinkKind Kind { get; set; }
    public Guid SourceId { get; private init; }
    public Guid AddedById { get; private init; }
    public DateTime CreatedAt { get; private init; }
    public DateTime UpdatedAt { get; set; }

    public static Link Between(Guid one, Guid other, LinkKind kind, Guid sourceId, Guid addedById, DateTime now)
    {
        if (one == other)
        {
            throw new ArgumentException("A link needs two different people.", nameof(other));
        }

        // The database compares the IDs as text, so they are put in order as text here too.
        var inOrder = string.CompareOrdinal(one.ToString("D"), other.ToString("D")) < 0;
        return new Link
        {
            PersonAId = inOrder ? one : other,
            PersonBId = inOrder ? other : one,
            Kind = kind,
            SourceId = sourceId,
            AddedById = addedById,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }
}
