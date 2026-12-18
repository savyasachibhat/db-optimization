using OrderDb.Api.Common;
using Xunit;

namespace OrderDb.Tests.Unit;

public class QueryCounterTests
{
    [Fact]
    public void Increment_AddsOneEachCall()
    {
        var counter = new QueryCounter();

        counter.Increment();
        counter.Increment();
        counter.Increment();

        Assert.Equal(3, counter.Count);
    }

    [Fact]
    public void NewCounter_StartsAtZero()
    {
        var counter = new QueryCounter();

        Assert.Equal(0, counter.Count);
    }
}
