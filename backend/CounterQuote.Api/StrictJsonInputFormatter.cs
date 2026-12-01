using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Formatters;

namespace CounterQuote.Api;

/// <summary>
/// JSON input formatter that rejects duplicate properties and applies the strict
/// API serializer options before model binding.
/// </summary>
public sealed class StrictJsonInputFormatter : TextInputFormatter
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    private readonly JsonSerializerOptions _options;

    public StrictJsonInputFormatter(JsonSerializerOptions options)
    {
        _options = options;

        SupportedMediaTypes.Add("application/json");
        SupportedEncodings.Add(StrictUtf8);
    }

    protected override bool CanReadType(Type type) => true;

    public override async Task<InputFormatterResult> ReadRequestBodyAsync(
        InputFormatterContext context,
        Encoding encoding)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(encoding);

        try
        {
            using var bodyBuffer = new MemoryStream();
            await context.HttpContext.Request.Body.CopyToAsync(bodyBuffer);

            byte[] bodyBytes = bodyBuffer.ToArray();
            int start = 0;
            if (bodyBytes.Length >= 3 &&
                bodyBytes[0] == 0xEF &&
                bodyBytes[1] == 0xBB &&
                bodyBytes[2] == 0xBF)
            {
                start = 3;
            }

            string body = StrictUtf8.GetString(bodyBytes, start, bodyBytes.Length - start);

            using JsonDocument document = JsonDocument.Parse(body);
            StrictJsonValidation.RejectDuplicateProperties(document.RootElement);

            object? model = JsonSerializer.Deserialize(body, context.ModelType, _options);
            return await InputFormatterResult.SuccessAsync(model);
        }
        catch (JsonException exception)
        {
            return await FailAsync(context, exception.Message);
        }
        catch (DecoderFallbackException exception)
        {
            return await FailAsync(context, exception.Message);
        }
    }

    private static async Task<InputFormatterResult> FailAsync(
        InputFormatterContext context,
        string message)
    {
        context.ModelState.TryAddModelError(context.ModelName ?? string.Empty, message);
        return await InputFormatterResult.FailureAsync();
    }
}
