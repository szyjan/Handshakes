using Handshakes.Api.Data;

namespace Handshakes.Api.Graph;

/// <summary>Holds the current graph. Read <see cref="Current"/> once per request, so that the whole answer fits together.</summary>
public class GraphStore(IServiceScopeFactory scopes)
{
    private volatile PeopleGraph? _current;

    public PeopleGraph Current => _current ?? throw new InvalidOperationException("The graph is not loaded yet.");

    public async Task LoadAsync(CancellationToken cancel = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        _current = await PeopleGraph.LoadAsync(scope.ServiceProvider.GetRequiredService<HandshakesDb>(), cancel);
    }
}
