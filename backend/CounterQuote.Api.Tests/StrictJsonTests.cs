using System.Text;
using System.Text.Json;
using CounterQuote.Api;
using CounterQuote.Api.Dtos;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Formatters;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CounterQuote.Api.Tests;

public class StrictJsonTests
{
    [Fact]
    public void Existing_frontend_put_payload_binds_with_strict_options()
    {
        const string payload =
            "{\"id\":7,\"customerName\":\"Rivera\",\"material\":\"Granite\",\"createdDate\":\"2026-11-30T12:34:56Z\"}";

        UpdateJobRequest? request = JsonSerializer.Deserialize<UpdateJobRequest>(
            payload,
            ApiJsonOptions.Create());

        Assert.NotNull(request);
        Assert.Equal(7, request.Id);
        Assert.Equal("Rivera", request.CustomerName);
        Assert.Equal("Granite", request.Material);
        Assert.Equal(new DateTime(2026, 11, 30, 12, 34, 56, DateTimeKind.Utc), request.CreatedDate.ToUniversalTime());
        Assert.Equal(JsonValueKind.Undefined, request.Design.ValueKind);
    }

    [Fact]
    public void Unknown_top_level_field_is_rejected()
    {
        const string payload =
            "{\"customerName\":\"Rivera\",\"material\":\"Granite\",\"surprise\":1}";

        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<SaveJobRequest>(
            payload,
            ApiJsonOptions.Create()));
    }

    [Fact]
    public void Duplicate_top_level_property_is_detected()
    {
        const string payload =
            "{\"customerName\":\"Rivera\",\"customerName\":\"Rivera\",\"material\":\"Granite\"}";

        using JsonDocument document = JsonDocument.Parse(payload);

        JsonException exception = Assert.Throws<JsonException>(() =>
            StrictJsonValidation.RejectDuplicateProperties(document.RootElement));

        Assert.Contains("Duplicate JSON property 'customerName'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Duplicate_nested_property_is_detected()
    {
        const string payload =
            "{\"customerName\":\"Rivera\",\"material\":\"Granite\"," +
            "\"rateCardRequest\":{\"rateCardId\":\"a\",\"rateCardVersion\":\"v1\",\"rateCardId\":\"b\"}}";

        using JsonDocument document = JsonDocument.Parse(payload);

        JsonException exception = Assert.Throws<JsonException>(() =>
            StrictJsonValidation.RejectDuplicateProperties(document.RootElement));

        Assert.Contains("Duplicate JSON property 'rateCardId'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Valid_utf8_body_without_bom_binds_request()
    {
        const string payload = "{\"customerName\":\"Rivera\",\"material\":\"Granite\"}";
        InputFormatterContext context = CreateContext(Encoding.UTF8.GetBytes(payload));

        InputFormatterResult result = await CreateFormatter().ReadRequestBodyAsync(
            context,
            new UTF8Encoding(false, true));

        Assert.False(result.HasError);
        Assert.True(result.IsModelSet);
        Assert.True(context.ModelState.IsValid);

        SaveJobRequest request = Assert.IsType<SaveJobRequest>(result.Model);
        Assert.Equal("Rivera", request.CustomerName);
        Assert.Equal("Granite", request.Material);
    }

    [Fact]
    public async Task Valid_utf8_body_with_bom_binds_request()
    {
        const string payload = "{\"customerName\":\"Rivera\",\"material\":\"Granite\"}";
        InputFormatterContext context = CreateContext(PrependBom(Encoding.UTF8.GetBytes(payload)));

        InputFormatterResult result = await CreateFormatter().ReadRequestBodyAsync(
            context,
            new UTF8Encoding(false, true));

        Assert.False(result.HasError);
        Assert.True(result.IsModelSet);
        Assert.True(context.ModelState.IsValid);

        SaveJobRequest request = Assert.IsType<SaveJobRequest>(result.Model);
        Assert.Equal("Rivera", request.CustomerName);
        Assert.Equal("Granite", request.Material);
    }

    [Fact]
    public async Task Invalid_utf8_body_without_bom_fails_model_binding_as_controlled_bad_request()
    {
        InputFormatterContext context = CreateContext(InvalidUtf8Body());

        InputFormatterResult result = await CreateFormatter().ReadRequestBodyAsync(
            context,
            new UTF8Encoding(false, true));

        Assert.True(result.HasError);
        Assert.False(result.IsModelSet);
        Assert.False(context.ModelState.IsValid);
        Assert.NotEmpty(context.ModelState.Values.SelectMany(entry => entry.Errors));
    }

    [Fact]
    public async Task Invalid_utf8_body_with_bom_fails_model_binding_as_controlled_bad_request()
    {
        InputFormatterContext context = CreateContext(PrependBom(InvalidUtf8Body()));

        InputFormatterResult result = await CreateFormatter().ReadRequestBodyAsync(
            context,
            new UTF8Encoding(false, true));

        Assert.True(result.HasError);
        Assert.False(result.IsModelSet);
        Assert.False(context.ModelState.IsValid);
        Assert.NotEmpty(context.ModelState.Values.SelectMany(entry => entry.Errors));
    }

    [Fact]
    public async Task Duplicate_properties_with_bom_are_rejected()
    {
        const string payload =
            "{\"customerName\":\"a\",\"customerName\":\"b\",\"material\":\"Granite\"}";
        InputFormatterContext context = CreateContext(PrependBom(Encoding.UTF8.GetBytes(payload)));

        InputFormatterResult result = await CreateFormatter().ReadRequestBodyAsync(
            context,
            new UTF8Encoding(false, true));

        Assert.True(result.HasError);
        Assert.False(result.IsModelSet);
        Assert.False(context.ModelState.IsValid);
        Assert.Contains(
            context.ModelState.Values.SelectMany(entry => entry.Errors).Select(error => error.ErrorMessage),
            message => message.Contains("Duplicate JSON property 'customerName'", StringComparison.Ordinal));
    }

    private static InputFormatterContext CreateContext(byte[] body)
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Body = new MemoryStream(body);
        var modelState = new ModelStateDictionary();

        return new InputFormatterContext(
            httpContext,
            string.Empty,
            modelState,
            new EmptyModelMetadataProvider().GetMetadataForType(typeof(SaveJobRequest)),
            (stream, encoding) => new StreamReader(
                stream,
                encoding,
                detectEncodingFromByteOrderMarks: true,
                leaveOpen: true));
    }

    private static StrictJsonInputFormatter CreateFormatter() =>
        new(ApiJsonOptions.Create());

    private static byte[] InvalidUtf8Body() =>
        [
            0x7B, 0x22, 0x63, 0x75, 0x73, 0x74, 0x6F, 0x6D, 0x65, 0x72,
            0x4E, 0x61, 0x6D, 0x65, 0x22, 0x3A, 0x22, 0xC3, 0x28, 0x22, 0x7D
        ];

    private static byte[] PrependBom(byte[] bytes)
    {
        byte[] result = new byte[bytes.Length + 3];
        result[0] = 0xEF;
        result[1] = 0xBB;
        result[2] = 0xBF;
        bytes.CopyTo(result, 3);
        return result;
    }
}
