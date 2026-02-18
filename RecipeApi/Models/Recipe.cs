using System;

namespace RecipeApi.Models;

public class Recipe
{
    public int Id { get; set; }
    public string Url { get; set; } = "";
    public string Host { get; set; } = "";
    public string Title { get; set; } = "";
    public string IngredientsJson { get; set; } = "[]";
    public string SourceJsonLd { get; set; } = ""; // デバッグ用（任意）
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}