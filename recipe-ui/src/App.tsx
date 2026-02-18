import "./App.css";
import { useEffect, useState } from "react";

type Recipe = {
  id: number;
  url: string;
  host: string;
  title: string;
  ingredientsJson: string;
  createdAtUtc: string;
};

export default function App() {
  const [url, setUrl] = useState("");
  const [query, setQuery] = useState("");
  const [recipes, setRecipes] = useState<Recipe[]>([]);
  const [msg, setMsg] = useState("");
  const [loading, setLoading] = useState(false);

  async function loadRecipes() {
    setLoading(true);
    setMsg("");
    try {
      const q = query.trim();
      const path = q ? `/api/recipes?query=${encodeURIComponent(q)}` : "/api/recipes";

      const res = await fetch(path);
      if (!res.ok) throw new Error(await res.text());
      setRecipes(await res.json());
    } catch (e: any) {
      setMsg(`エラー: ${e?.message ?? e}`);
    } finally {
      setLoading(false);
    }
  }

  async function importRecipe() {
    setLoading(true);
    setMsg("");
    try {
      const res = await fetch("/api/recipes/import", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ url: url.trim() }),
      });
      if (!res.ok) throw new Error(await res.text());
      setUrl("");
      setMsg("保存しました");
      await loadRecipes();
    } catch (e: any) {
      setMsg(`エラー: ${e?.message ?? e}`);
    } finally {
      setLoading(false);
    }
  }

  useEffect(() => {
    loadRecipes();
  }, []);

  return (
    <div className="page">
      <div className="card">
        <h1 className="title">Recipe Keeper</h1>

        <div className="row">
          <input
            className="input"
            placeholder="URL"
            value={url}
            onChange={(e) => setUrl(e.target.value)}
          />
          <button className="button" onClick={importRecipe}>
            {loading ? "Adding..." : "Add"}
          </button>
        </div>

        <div className="row">
          <input
            className="input"
            placeholder="Ingredient"
            value={query}
            onChange={(e) => setQuery(e.target.value)}
            onKeyDown={(e) => e.key === "Enter" && loadRecipes()}
          />
          <button className="button secondary" onClick={loadRecipes}>
            {loading ? "Searching..." : "Search"}
          </button>
          {msg && <div className="message">{msg}</div>}
        </div>

        <div className="list">
          {recipes.map((r) => (
            <div key={r.id} className="recipe">
              <div className="recipe-title">{r.title}</div>
              <a href={r.url} target="_blank" rel="noreferrer">
                {r.host}
              </a>
              <pre className="ingredients">
                {prettyIngredients(r.ingredientsJson)}
              </pre>
            </div>
          ))}
        </div>
      </div>
    </div>
  );
}

function prettyIngredients(json: string) {
  try {
    const arr = JSON.parse(json);
    if (Array.isArray(arr) && arr.length) return arr.join("\n");
    return "(材料が取得できませんでした)";
  } catch {
    return json;
  }
}
