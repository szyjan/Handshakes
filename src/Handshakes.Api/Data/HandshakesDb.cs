using Handshakes.Api.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Handshakes.Api.Data;

/// <summary>The database. The tables are described in docs/data-model-physical.md.</summary>
public class HandshakesDb(DbContextOptions<HandshakesDb> options) : DbContext(options)
{
    public DbSet<Person> People => Set<Person>();
    public DbSet<Link> Links => Set<Link>();
    public DbSet<Evidence> Evidence => Set<Evidence>();
    public DbSet<Picture> Pictures => Set<Picture>();
    public DbSet<Source> Sources => Set<Source>();
    public DbSet<Contributor> Contributors => Set<Contributor>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcConverter>();
        configurationBuilder.Properties<LinkKind>().HaveConversion<LowerCaseConverter<LinkKind>>();
        configurationBuilder.Properties<EvidenceType>().HaveConversion<LowerCaseConverter<EvidenceType>>();
        configurationBuilder.Properties<SourceKind>().HaveConversion<LowerCaseConverter<SourceKind>>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Source>(source =>
        {
            source.ToTable(t => t.HasCheckConstraint("CK_Sources_Kind", "Kind IN ('manual', 'sample', 'import')"));
            source.Property(s => s.Name).UseCollation("NOCASE");
            source.HasIndex(s => s.Name).IsUnique();
        });

        modelBuilder.Entity<Contributor>(contributor =>
        {
            contributor.HasOne<Person>().WithOne().HasForeignKey<Contributor>(c => c.PersonId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Person>(person =>
        {
            person.ToTable(t => t.HasCheckConstraint("CK_People_Name", "trim(Name) <> ''"));
            person.HasOne<Source>().WithMany().HasForeignKey(p => p.SourceId).OnDelete(DeleteBehavior.Restrict);
            person.HasOne<Contributor>().WithMany().HasForeignKey(p => p.AddedById).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Link>(link =>
        {
            link.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Links_PairOrder", "PersonAId < PersonBId");
                t.HasCheckConstraint("CK_Links_Kind", "Kind IN ('handshake', 'met')");
            });
            link.HasIndex(l => new { l.PersonAId, l.PersonBId }).IsUnique();
            link.HasOne<Person>().WithMany().HasForeignKey(l => l.PersonAId).OnDelete(DeleteBehavior.Cascade);
            link.HasOne<Person>().WithMany().HasForeignKey(l => l.PersonBId).OnDelete(DeleteBehavior.Cascade);
            link.HasOne<Source>().WithMany().HasForeignKey(l => l.SourceId).OnDelete(DeleteBehavior.Restrict);
            link.HasOne<Contributor>().WithMany().HasForeignKey(l => l.AddedById).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Evidence>(evidence =>
        {
            evidence.ToTable("Evidence", t =>
            {
                // The database cannot see here whether a photo has its picture. The backend checks that.
                t.HasCheckConstraint(
                    "CK_Evidence_Type",
                    "Type = 'photo' OR (Type IN ('note', 'quote') AND Text IS NOT NULL) OR (Type = 'article' AND Url IS NOT NULL)");
                // GLOB stops reading at a zero character, so the length is checked too.
                t.HasCheckConstraint(
                    "CK_Evidence_EventDate",
                    "EventDate IS NULL OR (length(CAST(EventDate AS BLOB)) IN (4, 7, 10) AND (" +
                    "EventDate GLOB '[0-9][0-9][0-9][0-9]' " +
                    "OR EventDate GLOB '[0-9][0-9][0-9][0-9]-[0-9][0-9]' " +
                    "OR EventDate GLOB '[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9]'))");
            });
            evidence.Property(e => e.Text).HasMaxLength(EvidenceRules.MaxTextLength);
            evidence.Property(e => e.QuotedPerson).HasMaxLength(EvidenceRules.MaxNameLength);
            evidence.Property(e => e.Url).HasMaxLength(EvidenceRules.MaxUrlLength);
            evidence.Property(e => e.Title).HasMaxLength(EvidenceRules.MaxTitleLength);
            evidence.Property(e => e.SiteName).HasMaxLength(EvidenceRules.MaxNameLength);
            evidence.Property(e => e.Summary).HasMaxLength(EvidenceRules.MaxSummaryLength);
            evidence.HasOne<Link>().WithMany().HasForeignKey(e => e.LinkId).OnDelete(DeleteBehavior.Cascade);
            evidence.HasOne<Source>().WithMany().HasForeignKey(e => e.SourceId).OnDelete(DeleteBehavior.Restrict);
            evidence.HasOne<Contributor>().WithMany().HasForeignKey(e => e.AddedById).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Picture>(picture =>
        {
            picture.ToTable(t => t.HasCheckConstraint("CK_Pictures_Owner", "(PersonId IS NULL) <> (EvidenceId IS NULL)"));
            picture.HasOne<Person>().WithOne().HasForeignKey<Picture>(p => p.PersonId).OnDelete(DeleteBehavior.Cascade);
            picture.HasOne<Evidence>().WithOne().HasForeignKey<Picture>(p => p.EvidenceId).OnDelete(DeleteBehavior.Cascade);
        });
    }

    /// <summary>SQLite does not remember that a date is UTC, so it is marked again when it is read.</summary>
    private sealed class UtcConverter() : ValueConverter<DateTime, DateTime>(
        value => value.ToUniversalTime(),
        value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private sealed class LowerCaseConverter<T>() : ValueConverter<T, string>(
        value => value.ToString().ToLowerInvariant(),
        value => Enum.Parse<T>(value, true)) where T : struct, Enum;
}
