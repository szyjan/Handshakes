using Handshakes.Api.Data;

namespace Handshakes.Api.Graph;

/// <summary>Holds the current graph. Read <see cref="Current"/> once per request, so that the whole answer fits together.</summary>
public sealed class GraphStore(IServiceScopeFactory scopes) : IDisposable
{
    private readonly SemaphoreSlim _turn = new(1, 1);

    private volatile PeopleGraph? _current;

    public PeopleGraph Current => _current ?? throw new InvalidOperationException("The graph is not loaded yet.");

    public async Task LoadAsync(CancellationToken cancel = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<HandshakesDb>();
        await using var transaction = await db.Database.BeginTransactionAsync(cancel);
        _current = await PeopleGraph.ReadAsync(db, cancel);
    }

    /// <summary>
    /// Changes the database and then the graph, one change at a time. The change only has to tell the database what to do,
    /// saving is done here. If anything fails, both stay as they were.
    /// </summary>
    public async Task<T> ChangeAsync<T>(Func<HandshakesDb, Task<T>> change, CancellationToken cancel)
    {
        await _turn.WaitAsync(cancel);
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<HandshakesDb>();
            await using var transaction = await db.Database.BeginTransactionAsync(cancel);
            var result = await change(db);
            if (await db.SaveChangesAsync(cancel) > 0)
            {
                // Read before the commit, so that nothing slow or likely to fail is left to do after it.
                var next = await PeopleGraph.ReadAsync(db, cancel);
                // From here on it no longer matters whether the browser still waits for the answer.
                await transaction.CommitAsync(CancellationToken.None);
                _current = next;
            }

            return result;
        }
        finally
        {
            _turn.Release();
        }
    }

    /// <summary>Changes something in the database that the graph does not hold, such as evidence.</summary>
    public async Task<T> ChangeDetailsAsync<T>(Func<HandshakesDb, Task<T>> change, CancellationToken cancel)
    {
        await _turn.WaitAsync(cancel);
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<HandshakesDb>();
            await using var transaction = await db.Database.BeginTransactionAsync(cancel);
            var result = await change(db);
            await db.SaveChangesAsync(cancel);
            await transaction.CommitAsync(CancellationToken.None);
            return result;
        }
        finally
        {
            _turn.Release();
        }
    }

    /// <summary>Replaces the whole database and then the graph, while no other change runs.</summary>
    /// <param name="next">The graph that the database will hold afterwards.</param>
    public async Task ReplaceAsync(PeopleGraph next, Func<Task> replaceDatabase, CancellationToken cancel)
    {
        await _turn.WaitAsync(cancel);
        try
        {
            await replaceDatabase();
            _current = next;
        }
        finally
        {
            _turn.Release();
        }
    }

    public void Dispose() => _turn.Dispose();
}
