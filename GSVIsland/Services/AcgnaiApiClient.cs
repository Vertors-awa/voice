using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GSVIsland.Services;

/// <summary>
/// ACGNAI OpenAI-compatible TTS API client.
/// </summary>
public static class AcgnaiApiClient
{
    private static readonly HttpClient HttpClient = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(120)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("ClassIsland-GSVIsland/2.0");
        return client;
    }

    public static async Task<IReadOnlyList<TtsModelOption>> GetModelsAsync(
        string baseUrl,
        string apiKey,
        CancellationToken cancellationToken = default)
    {
        ValidateCredentials(baseUrl, apiKey);
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"{NormalizeBaseUrl(baseUrl)}/models");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());

        using var response = await HttpClient.SendAsync(
            request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        var responseText = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"读取模型列表失败（HTTP {(int)response.StatusCode}）：{Limit(responseText)}");
        }

        using var document = JsonDocument.Parse(responseText);
        if (!document.RootElement.TryGetProperty("data", out var data) ||
            data.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException("模型列表响应格式不正确：未找到 data 数组。");
        }

        var models = new List<TtsModelOption>();
        foreach (var item in data.EnumerateArray())
        {
            if (!item.TryGetProperty("id", out var idElement))
                continue;

            var id = idElement.GetString();
            if (string.IsNullOrWhiteSpace(id))
                continue;

            var name = item.TryGetProperty("name", out var nameElement)
                ? nameElement.GetString() ?? string.Empty
                : string.Empty;
            models.Add(new TtsModelOption(id, name));
        }

        return models;
    }

    public static async Task SynthesizeToFileAsync(
        string baseUrl,
        string apiKey,
        string modelId,
        string voice,
        string input,
        string responseFormat,
        string extraParametersJson,
        string outputPath,
        CancellationToken cancellationToken = default)
    {
        ValidateCredentials(baseUrl, apiKey);
        if (string.IsNullOrWhiteSpace(modelId))
            throw new ArgumentException("请先填写 TTS 模型 ID。", nameof(modelId));
        if (string.IsNullOrWhiteSpace(voice))
            throw new ArgumentException("请填写音色，格式为 角色名#声音ID。", nameof(voice));
        if (string.IsNullOrWhiteSpace(input))
            throw new ArgumentException("合成文本不能为空。", nameof(input));
        if (input.Length > 4096)
            throw new ArgumentException("ACGNAI 单次最多接受 4096 个字符。", nameof(input));

        var format = responseFormat.Trim().ToLowerInvariant();
        if (format is not ("wav" or "mp3"))
            throw new ArgumentException("输出格式只支持 wav 或 mp3。", nameof(responseFormat));

        var body = new JsonObject
        {
            ["model"] = modelId.Trim(),
            ["input"] = input,
            ["voice"] = voice.Trim(),
            ["response_format"] = format
        };

        AddExtraParameters(body, extraParametersJson);

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"{NormalizeBaseUrl(baseUrl)}/audio/speech");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
        request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");

        using var response = await HttpClient.SendAsync(
            request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var errorText = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException(
                $"TTS 合成失败（HTTP {(int)response.StatusCode}）：{Limit(errorText)}");
        }

        var directory = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        var temporaryPath = outputPath + ".download";
        try
        {
            await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken))
            await using (var destination = new FileStream(
                temporaryPath, FileMode.Create, FileAccess.Write, FileShare.None,
                81920, useAsync: true))
            {
                await source.CopyToAsync(destination, cancellationToken);
            }

            if (new FileInfo(temporaryPath).Length == 0)
                throw new InvalidOperationException("TTS 接口返回了空音频文件。");

            File.Move(temporaryPath, outputPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    private static void AddExtraParameters(JsonObject body, string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return;

        JsonNode? node;
        try
        {
            node = JsonNode.Parse(json);
        }
        catch (JsonException exception)
        {
            throw new ArgumentException("扩展参数不是有效的 JSON。", nameof(json), exception);
        }

        if (node is not JsonObject extra)
            throw new ArgumentException("扩展参数必须是 JSON 对象，例如：{ \"textLanguage\": \"zh\" }。", nameof(json));

        var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "model", "input", "voice", "response_format"
        };

        foreach (var pair in extra)
        {
            if (reserved.Contains(pair.Key))
                throw new ArgumentException($"扩展参数不能覆盖保留字段：{pair.Key}");
            body[pair.Key] = pair.Value?.DeepClone();
        }
    }

    private static string NormalizeBaseUrl(string baseUrl)
    {
        var normalized = baseUrl.Trim().TrimEnd('/');
        if (normalized.EndsWith("/tts", StringComparison.OrdinalIgnoreCase))
            normalized += "/v1";
        return normalized;
    }

    private static void ValidateCredentials(string baseUrl, string apiKey)
    {
        if (!Uri.TryCreate(NormalizeBaseUrl(baseUrl), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            throw new ArgumentException("API 地址必须是有效的 HTTP/HTTPS URL。");
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new ArgumentException("请先填写 ACGNAI API Key。");
    }

    private static string Limit(string value) =>
        value.Length <= 1200 ? value : value[..1200] + "…";
}

public sealed record TtsModelOption(string Id, string Name)
{
    public override string ToString() =>
        string.IsNullOrWhiteSpace(Name) ? Id : $"{Id} — {Name}";
}
