using Handshakes.Api.Data;

namespace Handshakes.Api.Tests;

public class SearchNameTests
{
    [Theory]
    [InlineData("Łódź", "lodz")]
    [InlineData("Zażółć Gęślą Jaźń", "zazolc gesla jazn")]
    [InlineData("Søren Strauß", "soren strauss")]
    [InlineData("Ström", "strom")]
    [InlineData("李小龙", "李小龙")]
    public void Removes_accents_and_capitals(string name, string expected) =>
        Assert.Equal(expected, SearchName.From(name));
}
