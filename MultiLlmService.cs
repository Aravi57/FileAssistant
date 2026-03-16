using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

public sealed class MultiLlmService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _httpClient;
    private readonly string _apiKey;
    private readonly string? _model;

    public MultiLlmService()
    {
        _httpClient = new HttpClient();
        _apiKey = (Environment.GetEnvironmentVariable("OPENROUTER_API_KEY")
            ?? throw new InvalidOperationException("Set OPENROUTER_API_KEY before running the app.")).Trim();
        _model = Environment.GetEnvironmentVariable("OPENROUTER_MODEL")?.Trim();

        if (string.IsNullOrWhiteSpace(_apiKey))
        {
            throw new InvalidOperationException("OPENROUTER_API_KEY is empty after trimming whitespace.");
        }
    }

    public async Task<FileActionPlan> RouteFileCommandAsync(string userQuery)
    {
        if (string.IsNullOrWhiteSpace(userQuery))
        {
            throw new ArgumentException("User query is required.", nameof(userQuery));
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://openrouter.ai/api/v1/chat/completions")
        {
            Content = new StringContent(
                JsonSerializer.Serialize(BuildRequestBody(userQuery)),
                Encoding.UTF8,
                "application/json")
        };

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
        request.Headers.TryAddWithoutValidation("HTTP-Referer", "https://localhost");
        request.Headers.TryAddWithoutValidation("X-OpenRouter-Title", "FileAssistant");

        using var response = await _httpClient.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"OpenRouter request failed: {ReadErrorMessage(body)}");
        }

        var responseText = ReadResponseText(body);
        return ParsePlan(responseText);
    }

    private static string BuildRoutingPrompt(string userQuery) =>
        """
        You are a file operation router for a local Windows file assistant.
        Convert the user's request into exactly one JSON object.
        Return JSON only. Do not use markdown. Do not explain.

        Allowed actions:
        - list_files
        - list_directories
        - read_file
        - write_file
        - delete_file
        - unknown

        Rules:
        - Use Windows paths when present.
        - If the user asks to list files in a folder, action=list_files and path must be that folder.
        - If the user asks to list folders/directories, action=list_directories and path must be that folder.
        - If the user asks to read a file, action=read_file and path must be the file path.
        - If the user asks to create, save, overwrite, or update a file, action=write_file and include content.
        - If the user asks to remove a file, action=delete_file.
        - If path or intent is unclear, action=unknown.
        - Use an empty string for missing path or missing content.

        Return this shape:
        {"action":"list_files","path":"D:\\\\Docs","content":"","reason":"short reason"}

        User request:
        """ + userQuery;

    private object BuildRequestBody(string userQuery)
    {
        var body = new Dictionary<string, object?>
        {
            ["messages"] = new object[]
            {
                new
                {
                    role = "system",
                    content = "You are a file operation router. Reply with exactly one JSON object and no extra text."
                },
                new
                {
                    role = "user",
                    content = BuildRoutingPrompt(userQuery)
                }
            },
            ["response_format"] = new
            {
                type = "json_object"
            }
        };

        if (!string.IsNullOrWhiteSpace(_model))
        {
            body["model"] = _model;
        }

        return body;
    }

    private static string ReadResponseText(string body)
    {
        using var json = JsonDocument.Parse(body);
        if (json.RootElement.TryGetProperty("choices", out var choices)
            && choices.ValueKind == JsonValueKind.Array
            && choices.GetArrayLength() > 0)
        {
            var firstChoice = choices[0];
            if (firstChoice.TryGetProperty("message", out var message)
                && message.TryGetProperty("content", out var content))
            {
                return ReadMessageContent(content);
            }
        }

        return body;
    }

    private static FileActionPlan ParsePlan(string response)
    {
        var json = ExtractJsonObject(response);
        FileActionPlan? plan;
        try
        {
            plan = JsonSerializer.Deserialize<FileActionPlan>(json, JsonOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"The LLM returned invalid JSON: {TruncateForError(json)}", ex);
        }

        if (plan is null || string.IsNullOrWhiteSpace(plan.Action))
        {
            throw new InvalidOperationException($"The LLM did not return a valid file action. Raw response: {TruncateForError(response)}");
        }

        return plan with
        {
            Action = plan.Action.Trim().ToLowerInvariant(),
            Path = plan.Path?.Trim() ?? string.Empty,
            Content = plan.Content ?? string.Empty,
            Reason = plan.Reason ?? string.Empty
        };
    }

    private static string ExtractJsonObject(string response)
    {
        var trimmed = response.Trim();
        if (trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            var firstBrace = trimmed.IndexOf('{');
            var lastBrace = trimmed.LastIndexOf('}');
            if (firstBrace >= 0 && lastBrace > firstBrace)
            {
                return trimmed[firstBrace..(lastBrace + 1)];
            }
        }

        var jsonStart = trimmed.IndexOf('{');
        var jsonEnd = trimmed.LastIndexOf('}');
        if (jsonStart >= 0 && jsonEnd > jsonStart)
        {
            return trimmed[jsonStart..(jsonEnd + 1)];
        }

        return trimmed;
    }

    private static string ReadMessageContent(JsonElement content)
    {
        if (content.ValueKind == JsonValueKind.String)
        {
            return content.GetString() ?? string.Empty;
        }

        if (content.ValueKind == JsonValueKind.Array)
        {
            var parts = new List<string>();
            foreach (var item in content.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String)
                {
                    var text = item.GetString();
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        parts.Add(text);
                    }

                    continue;
                }

                if (item.ValueKind == JsonValueKind.Object
                    && item.TryGetProperty("type", out var type)
                    && string.Equals(type.GetString(), "text", StringComparison.OrdinalIgnoreCase)
                    && item.TryGetProperty("text", out var textElement))
                {
                    var text = textElement.GetString();
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        parts.Add(text);
                    }
                }
            }

            return string.Join(Environment.NewLine, parts);
        }

        return content.ToString();
    }

    private static string ReadErrorMessage(string body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            if (json.RootElement.TryGetProperty("error", out var error)
                && error.TryGetProperty("message", out var message))
            {
                return message.GetString() ?? body;
            }
        }
        catch (JsonException)
        {
        }

        return body;
    }

    private static string TruncateForError(string value)
    {
        const int maxLength = 400;
        var singleLine = value.ReplaceLineEndings(" ").Trim();
        return singleLine.Length <= maxLength
            ? singleLine
            : singleLine[..maxLength] + "...";
    }
}

public sealed record FileActionPlan(string Action, string Path, string Content, string Reason);
