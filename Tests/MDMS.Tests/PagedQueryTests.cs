using MDMS.Application.Common;
using Xunit;

namespace MDMS.Tests;

public sealed class PagedQueryTests
{
    [Fact]
    public void PageSizeAboveMaximumIsClampedTo100()
    {
        var query = new PagedQuery { PageSize = 101 };

        Assert.Equal(100, query.PageSize);
    }
}
