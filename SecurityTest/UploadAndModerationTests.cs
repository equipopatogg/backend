using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using SkiaSharp;

namespace SecurityTest;

/// <summary>Requisito 16 del docente y constitución §5: lo que se sube se revisa antes de guardarse; lo rechazado
/// (por tipo, tamaño o moderación) nunca llega al almacenamiento.</summary>
public sealed class UploadAndModerationTests : IClassFixture<SecurityFactory>
{
    private readonly SecurityFactory _factory;

    public UploadAndModerationTests(SecurityFactory factory)
    {
        _factory = factory;
    }

    private static byte[] Png()
    {
        using var bitmap = new SKBitmap(8, 8);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Orange);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static MultipartFormDataContent Form(byte[] bytes, string contentType, string fileName)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(file, "file", fileName);
        return form;
    }

    [Fact]
    public async Task TextFileDisguisedAsPng_IsRejectedByContent()
    {
        var user = await Sec.RegisterAsync(_factory);
        var before = _factory.Storage.PutCount;

        var response = await user.Client.PostAsync("/api/v1/users/me/avatar", Form("no soy una imagen"u8.ToArray(), "image/png", "foto.png"));

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity, "el tipo se comprueba por los bytes, no por la cabecera");
        _factory.Storage.PutCount.Should().Be(before);
    }

    [Fact]
    public async Task ScriptFileWithImageName_IsRejected()
    {
        var user = await Sec.RegisterAsync(_factory);

        var response = await user.Client.PostAsync("/api/v1/users/me/avatar",
            Form("<script>alert(1)</script>"u8.ToArray(), "image/jpeg", "foto.jpg.html"));

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task OversizedImage_IsRejectedBeforeModeration()
    {
        var user = await Sec.RegisterAsync(_factory);
        var before = _factory.Storage.PutCount;
        var huge = new byte[5 * 1024 * 1024 + 1];
        Png().CopyTo(huge, 0);

        var response = await user.Client.PostAsync("/api/v1/users/me/avatar", Form(huge, "image/png", "grande.png"));

        ((int)response.StatusCode).Should().BeOneOf(new[] { 413, 422 });
        _factory.Storage.PutCount.Should().Be(before);
    }

    [Fact]
    public async Task EmptyFile_IsRejected()
    {
        var user = await Sec.RegisterAsync(_factory);

        var response = await user.Client.PostAsync("/api/v1/users/me/avatar", Form([], "image/png", "vacia.png"));

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task InappropriateImage_IsNeverStored()
    {
        var user = await Sec.RegisterAsync(_factory);
        var before = _factory.Storage.PutCount;
        _factory.Moderation.RejectImages = true;
        try
        {
            var response = await user.Client.PostAsync("/api/v1/users/me/avatar", Form(Png(), "image/png", "foto.png"));

            response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
            (await Sec.CodeAsync(response)).Should().Be("CONTENT_REJECTED");
            _factory.Storage.PutCount.Should().Be(before, "lo rechazado no llega a S3");
        }
        finally
        {
            _factory.Moderation.RejectImages = false;
        }
    }

    [Fact]
    public async Task ApprovedImage_IsStoredAfterModeration()
    {
        var user = await Sec.RegisterAsync(_factory);
        var before = _factory.Storage.PutCount;

        var response = await user.Client.PostAsync("/api/v1/users/me/avatar", Form(Png(), "image/png", "foto.png"));

        response.StatusCode.Should().Be(HttpStatusCode.OK, "control: una imagen válida sí se guarda");
        _factory.Storage.PutCount.Should().BeGreaterThan(before);
    }

    [Fact]
    public async Task InappropriateGroupName_IsRejectedAndNotCreated()
    {
        var user = await Sec.RegisterAsync(_factory);

        var response = await user.Client.PostAsJsonAsync("/api/v1/groups", new Dictionary<string, object?> { ["name"] = "reject grupo" });

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await Sec.CodeAsync(response)).Should().Be("CONTENT_REJECTED");
        (await user.Client.GetStringAsync("/api/v1/groups")).Should().NotContain("reject grupo");
    }

    [Theory]
    [InlineData("game")]
    [InlineData("condition")]
    [InlineData("reward")]
    public async Task InappropriateContractText_IsRejected(string field)
    {
        var owner = await Sec.RegisterAsync(_factory);
        var (groupId, _) = await Sec.CreateGroupAsync(owner.Client);
        _factory.PadMembers(groupId);
        var body = new Dictionary<string, object?>
        {
            ["game"] = "Valorant",
            ["condition"] = "Ganar tres partidas seguidas",
            ["reward"] = "Unos tacos al pastor",
            ["deadline"] = DateTimeOffset.UtcNow.AddDays(7).ToString("O"),
            ["bond_required"] = 25,
            ["target_type"] = "group",
            ["target_id"] = null,
            ["source"] = "manual"
        };
        body[field] = "reject este texto";

        var response = await owner.Client.PostAsJsonAsync($"/api/v1/groups/{groupId}/contracts", body);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await Sec.CodeAsync(response)).Should().Be("CONTENT_REJECTED");
    }

    [Fact]
    public async Task MoneyInTheReward_IsRejected()
    {
        var owner = await Sec.RegisterAsync(_factory);
        var (groupId, _) = await Sec.CreateGroupAsync(owner.Client);
        _factory.PadMembers(groupId);

        var response = await owner.Client.PostAsJsonAsync($"/api/v1/groups/{groupId}/contracts", new Dictionary<string, object?>
        {
            ["game"] = "Valorant",
            ["condition"] = "Ganar tres partidas seguidas",
            ["reward"] = "Te pago 200 pesos",
            ["deadline"] = DateTimeOffset.UtcNow.AddDays(7).ToString("O"),
            ["bond_required"] = 25,
            ["target_type"] = "group",
            ["target_id"] = null,
            ["source"] = "manual"
        });

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity, "PactoGG no maneja dinero real");
    }
}
