using Microsoft.AspNetCore.Http.HttpResults;

namespace Handshakes.Api.Features;

public static class PersonId
{
    /// <summary>Reads the ID of a person from an address.</summary>
    public static bool TryRead(string text, out Guid id)
    {
        id = default;
        // The length matters too, because TryParseExact ignores spaces and line breaks around the ID.
        return text.Length == 36 && Guid.TryParseExact(text, "D", out id);
    }

    public static ValidationProblem Wrong(string name) => TypedResults.ValidationProblem(
        new Dictionary<string, string[]> { [name] = ["This is not the ID of a person."] });
}
