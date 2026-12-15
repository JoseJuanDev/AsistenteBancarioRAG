using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.AI;
using OllamaSharp;

var url = new Uri("http://localhost:11434");
IChatClient chat = new OllamaApiClient(url, "qwen2.5:3b");
IEmbeddingGenerator<string, Embedding<float>> embeddings = new OllamaApiClient(url, "bge-m3");

await using var db = new SqlConnection(
    "Server=JJ-DESARROLLO\\MSSQLSERVER2025;Database=RagDemo;Integrated Security=True;TrustServerCertificate=True");
await db.OpenAsync();

async Task<string> Vectorizar(string texto) =>
    JsonSerializer.Serialize((await embeddings.GenerateVectorAsync(texto)).ToArray());

// Carga datos ficticios solo la primera vez
var total = (int)(await new SqlCommand("SELECT COUNT(*) FROM Fragmentos", db).ExecuteScalarAsync())!;
if (total == 0)
{
    string[] textos =
    [
        "La reposición de una tarjeta por robo o extravío cuesta $150 más IVA.",
        "La fecha de corte de la tarjeta Clásica es el día 12 de cada mes.",
        "Las aclaraciones de cargos se deben presentar dentro de los 90 días posteriores al corte."
    ];
    foreach (var t in textos)
    {
        var insert = new SqlCommand(
            "INSERT INTO Fragmentos (Texto, Vector) VALUES (@t, CAST(@v AS VECTOR(1024)))", db);
        insert.Parameters.AddWithValue("@t", t);
        insert.Parameters.AddWithValue("@v", await Vectorizar(t));
        await insert.ExecuteNonQueryAsync();
    }
}

while (true)
{
    Console.Write("\nPregunta (Enter para salir): ");
    var pregunta = Console.ReadLine();
    if (string.IsNullOrWhiteSpace(pregunta)) break;

    var buscar = new SqlCommand(
        "SELECT TOP 2 Texto FROM Fragmentos " +
        "ORDER BY VECTOR_DISTANCE('cosine', Vector, CAST(@v AS VECTOR(1024)))", db);
    buscar.Parameters.AddWithValue("@v", await Vectorizar(pregunta));

    var contexto = new List<string>();
    await using (var r = await buscar.ExecuteReaderAsync())
        while (await r.ReadAsync()) contexto.Add(r.GetString(0));

    var prompt = $"""
        Responde en español usando solo este contexto. Si la respuesta no está, di que no la sabes.
        Contexto:
        {string.Join("\n", contexto)}

        Pregunta: {pregunta}
        """;

    Console.WriteLine((await chat.GetResponseAsync(prompt)).Text);
}