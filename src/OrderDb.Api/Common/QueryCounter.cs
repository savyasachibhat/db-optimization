namespace OrderDb.Api.Common;

// Scoped per-request, so each request can report exactly how many SQL commands it issued -
// the N+1 demo endpoints use this to prove the difference in query count, not just assert
// "it feels faster".
public class QueryCounter
{
    public int Count { get; private set; }

    public void Increment() => Count++;
}
