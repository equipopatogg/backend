using FluentAssertions;
using MongoDB.Bson;
using Pactogg.Api.Common;

namespace UnitTest;

/// <summary>Paginación por cursor compartida por todos los listados (DESC_BACK 9).</summary>
public sealed class ListQueryTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(20)]
    [InlineData(50)]
    public void ValidateLimit_AcceptsOneToFifty(int limit)
    {
        var action = () => ListQuery.ValidateLimit(limit);

        action.Should().NotThrow();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(51)]
    [InlineData(10000)]
    public void ValidateLimit_OutOfRange_Returns422(int limit)
    {
        var action = () => ListQuery.ValidateLimit(limit);

        var error = action.Should().Throw<ApiException>().Which;
        error.StatusCode.Should().Be(422);
        error.Code.Should().Be(ErrorCodes.ValidationError);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ParseCursor_EmptyMeansFirstPage(string? cursor) =>
        ListQuery.ParseCursor(cursor).Should().BeNull();

    [Fact]
    public void ParseCursor_ValidObjectId_IsReturned()
    {
        var id = ObjectId.GenerateNewId();

        ListQuery.ParseCursor(id.ToString()).Should().Be(id);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("{\"$gt\":\"\"}")]
    [InlineData("0000000000000000000000000")]
    [InlineData("zzzzzzzzzzzzzzzzzzzzzzzz")]
    public void ParseCursor_Invalid_Returns422(string cursor)
    {
        var action = () => ListQuery.ParseCursor(cursor);

        action.Should().Throw<ApiException>().Which.Code.Should().Be(ErrorCodes.ValidationError);
    }

    [Fact]
    public void NormalizeText_TrimsAndTreatsBlankAsNull()
    {
        ListQuery.NormalizeText("  halo  ", 10, "q").Should().Be("halo");
        ListQuery.NormalizeText("   ", 10, "q").Should().BeNull();
        ListQuery.NormalizeText(null, 10, "q").Should().BeNull();
    }

    [Fact]
    public void NormalizeText_ExactlyMaxIsAcceptedAndLongerNamesTheField()
    {
        ListQuery.NormalizeText(new string('a', 10), 10, "q").Should().HaveLength(10);

        var action = () => ListQuery.NormalizeText(new string('a', 11), 10, "busqueda");

        action.Should().Throw<ApiException>().Which.Message.Should().Contain("busqueda");
    }
}
