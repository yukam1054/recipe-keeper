using System.Text.Json;
using HtmlAgilityPack;

namespace RecipeApi.Services;

public static class RecipeExtractor
{
    public sealed record ExtractedRecipe(
        string Title,
        List<string> Ingredients,
        string? RawJsonLd
    );

    public static async Task<ExtractedRecipe?> ExtractFromUrlAsync(string url, CancellationToken ct = default)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException("Invalid URL", nameof(url));
        }

        using var http = new HttpClient(new HttpClientHandler
        {
            AutomaticDecompression = System.Net.DecompressionMethods.All
        });

        // ブロック回避の最低限（サイトによっては403のこともある）
        http.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (Macintosh; Intel Mac OS X) AppleWebKit/537.36 (KHTML, like Gecko) Chrome Safari");

        using var resp = await http.GetAsync(uri, ct);
        resp.EnsureSuccessStatusCode();

        var html = await resp.Content.ReadAsStringAsync(ct);

        var doc = new HtmlDocument();
        doc.LoadHtml(html);

        var scripts = doc.DocumentNode.SelectNodes("//script[@type='application/ld+json']");
        if (scripts == null || scripts.Count == 0) return null;

        foreach (var s in scripts)
        {
            var raw = (s.InnerText ?? "").Trim();
            if (string.IsNullOrWhiteSpace(raw)) continue;

            // まれに余計な改行やコメントっぽいものが混ざるので、パース失敗はスキップ
            JsonDocument? jd = null;
            try { jd = JsonDocument.Parse(raw); }
            catch { continue; }

            var found = FindRecipeObject(jd.RootElement);
            if (found is null) continue;

            var title = GetString(found.Value, "name") ?? "";
            var ingredients = GetStringArray(found.Value, "recipeIngredient");

            // たまに recipeIngredients / ingredients のサイトもある（保険）
            if (ingredients.Count == 0) ingredients = GetStringArray(found.Value, "ingredients");
            if (ingredients.Count == 0) ingredients = GetStringArray(found.Value, "recipeIngredients");

            if (string.IsNullOrWhiteSpace(title) && ingredients.Count == 0)
                continue;

            return new ExtractedRecipe(title, ingredients, raw);
        }

        return null;
    }

    // ---- JSON-LD から @type=Recipe を探す（配列 / @graph / 入れ子対応） ----

    private static JsonElement? FindRecipeObject(JsonElement root)
    {
        // ルートが配列
        if (root.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in root.EnumerateArray())
            {
                var r = FindRecipeObject(item);
                if (r is not null) return r;
            }
            return null;
        }

        if (root.ValueKind != JsonValueKind.Object) return null;

        // 直接 @type が Recipe？
        if (IsRecipeType(root)) return root;

        // @graph の中？
        if (root.TryGetProperty("@graph", out var graph))
        {
            var r = FindRecipeObject(graph);
            if (r is not null) return r;
        }

        // よくある入れ子（mainEntity / itemListElement / etc.）もとりあえず深掘り
        foreach (var prop in root.EnumerateObject())
        {
            if (prop.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
            {
                var r = FindRecipeObject(prop.Value);
                if (r is not null) return r;
            }
        }

        return null;
    }

    private static bool IsRecipeType(JsonElement obj)
    {
        if (!obj.TryGetProperty("@type", out var t)) return false;

        return t.ValueKind switch
        {
            JsonValueKind.String => StringEqualsRecipe(t.GetString()),
            JsonValueKind.Array => t.EnumerateArray().Any(x => x.ValueKind == JsonValueKind.String && StringEqualsRecipe(x.GetString())),
            _ => false
        };
    }

    private static bool StringEqualsRecipe(string? s)
        => !string.IsNullOrWhiteSpace(s) && s.Trim().Equals("Recipe", StringComparison.OrdinalIgnoreCase);

    private static string? GetString(JsonElement obj, string prop)
    {
        if (!obj.TryGetProperty(prop, out var v)) return null;
        return v.ValueKind == JsonValueKind.String ? v.GetString() : v.ToString();
    }

    private static List<string> GetStringArray(JsonElement obj, string prop)
    {
        if (!obj.TryGetProperty(prop, out var v)) return new List<string>();

        if (v.ValueKind == JsonValueKind.Array)
        {
            var list = new List<string>();
            foreach (var x in v.EnumerateArray())
            {
                if (x.ValueKind == JsonValueKind.String)
                {
                    var s = x.GetString();
                    if (!string.IsNullOrWhiteSpace(s)) list.Add(s.Trim());
                }
                else if (x.ValueKind == JsonValueKind.Object)
                {
                    // まれに { "text": "..." } 形式がある
                    var text = GetString(x, "text");
                    if (!string.IsNullOrWhiteSpace(text)) list.Add(text.Trim());
                }
                else
                {
                    var s = x.ToString();
                    if (!string.IsNullOrWhiteSpace(s)) list.Add(s.Trim());
                }
            }
            return list;
        }

        // 文字列で来ることもある
        if (v.ValueKind == JsonValueKind.String)
        {
            var s = v.GetString();
            return string.IsNullOrWhiteSpace(s) ? new List<string>() : new List<string> { s.Trim() };
        }

        return new List<string>();
    }
}
