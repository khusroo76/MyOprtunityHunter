using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace OpportunityHunter;

/// <summary>
/// Thin <see cref="HttpClient"/> wrapper around DeepSeek's OpenAI-compatible chat completions endpoint.
/// No agent framework, no SDK: one request in, one assistant message out.
/// </summary>
public sealed class DeepSeekClient : IDisposable
{
    private const string EndpointUrl = "https://api.deepseek.com/v1/chat/completions";
    private const string ModelName = "deepseek-chat";
    private const int MaxErrorBodyLength = 800;

    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _httpClient;
    private readonly string _apiKey;
    private readonly bool _ownsHttpClient;

    private bool _disposed;

    /// <summary>
    /// Initializes a new instance that creates and owns its own <see cref="HttpClient"/> with a 120 second timeout.
    /// </summary>
    /// <param name="apiKey">The DeepSeek API key.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="apiKey"/> is null, empty, or whitespace.</exception>
    public DeepSeekClient(string apiKey)
        : this(apiKey, new HttpClient { Timeout = TimeSpan.FromSeconds(120) }, ownsHttpClient: true)
    {
    }

    /// <summary>
    /// Initializes a new instance that reuses a caller-supplied <see cref="HttpClient"/>.
    /// </summary>
    /// <param name="apiKey">The DeepSeek API key.</param>
    /// <param name="httpClient">The client to send requests with; it is not disposed by this class.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="apiKey"/> is null, empty, or whitespace.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="httpClient"/> is null.</exception>
    public DeepSeekClient(string apiKey, HttpClient httpClient)
        : this(apiKey, httpClient, ownsHttpClient: false)
    {
    }

    /// <summary>
    /// Initializes a new instance with explicit ownership of the supplied <see cref="HttpClient"/>.
    /// </summary>
    /// <param name="apiKey">The DeepSeek API key.</param>
    /// <param name="httpClient">The client to send requests with.</param>
    /// <param name="ownsHttpClient">Whether <see cref="Dispose"/> should dispose <paramref name="httpClient"/>.</param>
    private DeepSeekClient(string apiKey, HttpClient httpClient, bool ownsHttpClient)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        ArgumentNullException.ThrowIfNull(httpClient);

        _apiKey = apiKey;
        _httpClient = httpClient;
        _ownsHttpClient = ownsHttpClient;
    }

    /// <summary>
    /// Sends a single user prompt to DeepSeek and returns the assistant's reply.
    /// </summary>
    /// <param name="prompt">The full prompt text.</param>
    /// <param name="ct">Cancellation token for the HTTP call.</param>
    /// <returns>The trimmed contents of <c>choices[0].message.content</c>.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="prompt"/> is null, empty, or whitespace.</exception>
    /// <exception cref="HttpRequestException">Thrown when DeepSeek returns a non-success status code.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the response body is not the expected chat completion shape.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when the instance has already been disposed.</exception>
    public async Task<string> ChatAsync(string prompt, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prompt);
        ObjectDisposedException.ThrowIf(_disposed, this);

        var payload = new
        {
            model = ModelName,
            messages = new[] { new { role = "user", content = prompt } },
            stream = false,
        };

        string requestJson = JsonSerializer.Serialize(payload, SerializerOptions);

        using var request = new HttpRequestMessage(HttpMethod.Post, EndpointUrl)
        {
            Content = new StringContent(requestJson, Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using HttpResponseMessage response = await _httpClient
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct)
            .ConfigureAwait(false);

        string responseBody = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"DeepSeek returned HTTP {(int)response.StatusCode} {response.ReasonPhrase}: {Truncate(responseBody)}",
                inner: null,
                response.StatusCode);
        }

        return ExtractContent(responseBody);
    }

    /// <summary>
    /// Releases the underlying <see cref="HttpClient"/> if this instance created it.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_ownsHttpClient)
        {
            _httpClient.Dispose();
        }
    }

    /// <summary>
    /// Extracts <c>choices[0].message.content</c> from a chat completion response body.
    /// </summary>
    /// <param name="responseBody">The raw JSON response.</param>
    /// <returns>The assistant message content.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the body is invalid JSON or lacks the expected fields.</exception>
    private static string ExtractContent(string responseBody)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(responseBody);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException(
                $"DeepSeek returned a response that is not valid JSON: {Truncate(responseBody)}", ex);
        }

        using (document)
        {
            JsonElement root = document.RootElement;

            if (root.TryGetProperty("choices", out JsonElement choices)
                && choices.ValueKind == JsonValueKind.Array
                && choices.GetArrayLength() > 0
                && choices[0].TryGetProperty("message", out JsonElement message)
                && message.TryGetProperty("content", out JsonElement content)
                && content.ValueKind == JsonValueKind.String)
            {
                string? text = content.GetString();
                if (!string.IsNullOrWhiteSpace(text))
                {
                    return text.Trim();
                }
            }
        }

        throw new InvalidOperationException(
            $"DeepSeek response did not contain choices[0].message.content: {Truncate(responseBody)}");
    }

    /// <summary>
    /// Shortens a response body so error messages stay readable on the console.
    /// </summary>
    /// <param name="value">The text to shorten.</param>
    /// <returns>The original text, or its first <see cref="MaxErrorBodyLength"/> characters followed by an ellipsis.</returns>
    private static string Truncate(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        return value.Length <= MaxErrorBodyLength ? value : value[..MaxErrorBodyLength] + "...";
    }
}
