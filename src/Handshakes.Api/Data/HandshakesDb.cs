using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Handshakes.Api.Data;

/// <summary>The database. The tables are described in docs/data-model-physical.md.</summary>
public class HandshakesDb(DbContextOptions<HandshakesDb> options) : DbContext(options)
{
    public DbSet<Person> People => Set<Person>();
    public DbSet<Link> Links => Set<Link>();
    public DbSet<Source> Sources => Set<Source>();
    public DbSet<Contributor> Contributors => Set<Contributor>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configuration)
    {
        configuration.Properties<DateTime>().HaveConversion<UtcConverter>();
        configuration.Properties<LinkKind>().HaveConversion<LowerCaseConverter<LinkKind>>();
        configuration.Properties<SourceKind>().HaveConversion<LowerCaseConverter<SourceKind>>();
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Source>(source =>
        {
            source.ToTable(t => t.HasCheckConstraint("CK_Sources_Kind", "Kind IN ('manual', 'sample', 'import')"));
            source.Property(s => s.Name).UseCollation("NOCASE");
            source.HasIndex(s => s.Name).IsUnique();
        });

        model.Entity<Contributor>(contributor =>
        {
            contributor.HasOne<Person>().WithOne().HasForeignKey<Contributor>(c => c.PersonId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        model.Entity<Person>(person =>
        {
            person.ToTable(t => t.HasCheckConstraint("CK_People_Name", "trim(Name) <> ''"));
            person.HasOne<Source>().WithMany().HasForeignKey(p => p.SourceId).OnDelete(DeleteBehavior.Restrict);
            person.HasOne<Contributor>().WithMany().HasForeignKey(p => p.AddedById).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<Link>(link =>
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
    }

    /// <summary>SQLite does not remember that a date is UTC, so it is marked again when it is read.</summary>
    private class UtcConverter() : ValueConverter<DateTime, DateTime>(
        value => value.ToUniversalTime(),
        value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private class LowerCaseConverter<T>() : ValueConverter<T, string>(
        value => value.ToString().ToLowerInvariant(),
        value => Enum.Parse<T>(value, true)) where T : struct, Enum;
}
