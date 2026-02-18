using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RecipeApi.Data;
using RecipeApi.Models;
using RecipeApi.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(opt =>
    opt.UseSqlite("Data Source=recipes.db"));

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Vite proxyを使うならCORSは不要寄りだけど、念のためローカルだけ許可
builder.Services.AddCors(opt =>
{
    opt.AddPolicy("dev", p =>
        p.WithOrigins("http://localhost:5173")
         .AllowAnyHeader()
         .AllowAnyMethod());
});

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();

app.UseCors("dev");

// DB自動作成（勉強用に簡略化：移行なしで動かす）
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.EnsureCreatedAsync();
}

app.MapPost("/api/recipes/import", async (ImportRequest req, AppDbContext db, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(req.Url))
        return Results.BadRequest(new { error = "url is required" });

    // 既存URLがあればそのまま返す（個人用ならこれで十分）
    var existing = await db.Recipes.FirstOrDefaultAsync(r => r.Url == req.Url, ct);
    if (existing is not null) return Results.Ok(ToDto(existing));

    ExtractedOrNull extracted;
    try
    {
        var ext = await RecipeExtractor.ExtractFromUrlAsync(req.Url.Trim(), ct);
        extracted = ext is null
            ? new ExtractedOrNull(null, null, null)
            : new ExtractedOrNull(ext.Title, ext.Ingredients, ext.RawJsonLd);
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { error = $"fetch/parse failed: {ex.Message}" });
    }

    var uri = new Uri(req.Url.Trim());
    var title = extracted.Title ?? "";
    var ingredients = extracted.Ingredients ?? new List<string>();

    // 取れない時は空でも保存（URLブックマーク用途として）
    var recipe = new Recipe
    {
        Url = req.Url.Trim(),
        Host = uri.Host,
        Title = title,
        IngredientsJson = JsonSerializer.Serialize(ingredients),
        SourceJsonLd = extracted.RawJsonLd ?? ""
    };

    db.Recipes.Add(recipe);
    await db.SaveChangesAsync(ct);

    return Results.Ok(ToDto(recipe));
});

app.MapGet("/api/recipes", async (string? query, AppDbContext db, CancellationToken ct) =>
{
    var q = query?.Trim();
    var list = await db.Recipes
        .OrderByDescending(r => r.CreatedAtUtc)
        .Take(500)
        .ToListAsync(ct);

    if (string.IsNullOrWhiteSpace(q))
        return Results.Ok(list.Select(ToDto));

    bool Match(Recipe r)
    {
        if (!string.IsNullOrWhiteSpace(r.Title) && r.Title.Contains(q, StringComparison.OrdinalIgnoreCase))
            return true;

        try
        {
            var ingredients = JsonSerializer.Deserialize<List<string>>(r.IngredientsJson) ?? new();
            return ingredients.Any(x => x != null && x.Contains(q, StringComparison.OrdinalIgnoreCase));
        }
        catch
        {
            // 念のため：JSON壊れてても文字列で当てる
            return r.IngredientsJson.Contains(q, StringComparison.OrdinalIgnoreCase);
        }
    }

    var filtered = list.Where(Match).Select(ToDto);
    return Results.Ok(filtered);
});

app.MapGet("/api/recipes/{id:int}", async (int id, AppDbContext db, CancellationToken ct) =>
{
    var r = await db.Recipes.FindAsync(new object?[] { id }, ct);
    return r is null ? Results.NotFound() : Results.Ok(ToDto(r));
});

app.MapDelete("/api/recipes/{id:int}", async (int id, AppDbContext db, CancellationToken ct) =>
{
    var r = await db.Recipes.FindAsync(new object?[] { id }, ct);
    if (r is null) return Results.NotFound();

    db.Recipes.Remove(r);
    await db.SaveChangesAsync(ct);
    return Results.NoContent();
});

app.Run();

static RecipeDto ToDto(Recipe r) => new(
    r.Id,
    r.Url,
    r.Host,
    r.Title,
    r.IngredientsJson,
    r.CreatedAtUtc
);

record ImportRequest(string Url);

record RecipeDto(
    int Id,
    string Url,
    string Host,
    string Title,
    string IngredientsJson,
    DateTime CreatedAtUtc
);

// nullableをまとめるだけ（見た目用）
record ExtractedOrNull(string? Title, List<string>? Ingredients, string? RawJsonLd);
