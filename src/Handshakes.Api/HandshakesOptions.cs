namespace Handshakes.Api;

/// <summary>
/// The "Handshakes" section of the configuration. Values that differ per computer, such as the data folder,
/// are set as environment variables (Handshakes__DataFolder) in local-env.cmd, never in appsettings.json,
/// because that file is public.
/// </summary>
public class HandshakesOptions
{
    public const string Section = "Handshakes";

    /// <summary>The folder that holds the database. It must never be inside the repository.</summary>
    public string DataFolder { get; set; } = "";

    /// <summary>Whether to fill an empty database with made-up people.</summary>
    public bool SampleData { get; set; }
}
