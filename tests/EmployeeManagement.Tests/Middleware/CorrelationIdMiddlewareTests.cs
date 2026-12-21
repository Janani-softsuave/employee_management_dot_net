using EmployeeManagement.Api.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace EmployeeManagement.Tests.Middleware;

public class CorrelationIdMiddlewareTests
{
    [Theory]
    [InlineData("abc-123")]
    [InlineData("0HN1_trace.id")]
    public void ResolveCorrelationId_SafeValue_IsKept(string incoming)
    {
        Assert.Equal(incoming, CorrelationIdMiddleware.ResolveCorrelationId(incoming));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("has space")]
    [InlineData("line\nbreak")]
    [InlineData("<script>")]
    public void ResolveCorrelationId_MissingOrUnsafe_GeneratesNewId(string? incoming)
    {
        var id = CorrelationIdMiddleware.ResolveCorrelationId(incoming);

        Assert.NotEqual(incoming, id);
        Assert.Matches("^[a-f0-9]{32}$", id);
    }

    [Fact]
    public void ResolveCorrelationId_TooLong_GeneratesNewId()
    {
        var tooLong = new string('a', 65);

        Assert.NotEqual(tooLong, CorrelationIdMiddleware.ResolveCorrelationId(tooLong));
    }

    [Fact]
    public async Task InvokeAsync_StoresIdInItemsAndCallsNext()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers[CorrelationIdMiddleware.HeaderName] = "req-42";
        var nextCalled = false;
        var sut = new CorrelationIdMiddleware(_ => { nextCalled = true; return Task.CompletedTask; },
            NullLogger<CorrelationIdMiddleware>.Instance);

        await sut.InvokeAsync(context);

        Assert.True(nextCalled);
        Assert.Equal("req-42", context.Items[CorrelationIdMiddleware.ItemKey]);
    }
}
