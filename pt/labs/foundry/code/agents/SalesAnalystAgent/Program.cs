using Azure.AI.Projects;
using Azure.AI.Projects.OpenAI;
using Azure.Identity;
using Microsoft.Extensions.Configuration;
using System.ClientModel;
using System.Text.Json;
using OpenAI.Responses;

#pragma warning disable OPENAI001

// =====================================================================
//  SalesAnalyst — Agente no-code com Code Interpreter
//  Challenge 2 do Lab 4
//
//  Cria o agente SalesAnalyst no Foundry com a tool Code Interpreter
//  e abre um chat interativo para testes.
// =====================================================================

var config = new ConfigurationBuilder()
    .SetBasePath(Directory.GetCurrentDirectory())
    .AddJsonFile("appsettings.json", optional: false)
    .Build();

var foundryEndpoint = config["FoundryProjectEndpoint"]
    ?? throw new InvalidOperationException("FoundryProjectEndpoint não configurado em appsettings.json");
var modelDeployment = config["ModelDeploymentName"] ?? "gpt-4.1";

var instructions = """
    Você é SalesAnalyst, um analista de dados de vendas da Contoso Retail.

    Seu papel é receber dados de vendas (em texto, CSV ou como descrição),
    analisá-los e gerar insights úteis para a equipe comercial.

    Capacidades:
    1. Quando receber dados de vendas, use o Code Interpreter para:
       - Calcular totais, médias e tendências.
       - Gerar gráficos de barras, linhas ou pizza conforme apropriado.
       - Identificar os produtos ou categorias mais vendidos.
    2. Apresente os resultados de forma clara e executiva.
    3. Se o usuário enviar um arquivo CSV, analise-o automaticamente.

    Regras:
    - Responda sempre em português.
    - Gere gráficos quando os dados permitirem.
    - Inclua sempre um resumo executivo em texto além do gráfico.
    - Use cores profissionais nas visualizações.
    """;

// --- Cliente do projeto Foundry ---
AIProjectClient projectClient = new(
    endpoint: new Uri(foundryEndpoint),
    tokenProvider: new DefaultAzureCredential());

// --- Criar o agente SalesAnalyst com Code Interpreter ---
Console.WriteLine("========================================");
Console.WriteLine(" SalesAnalyst - Code Interpreter Agent");
Console.WriteLine("========================================");
Console.WriteLine();

const string agentName = "SalesAnalyst";

Console.WriteLine($"[Foundry] Procurando agente '{agentName}'...");
bool exists = false;
try
{
    var existing = projectClient.Agents.GetAgent(agentName);
    Console.WriteLine($"[Foundry] Agente '{agentName}' encontrado.");
    Console.Write($"[Foundry] Deseja substituir por uma nova versão? (s/N): ");
    var answer = Console.ReadLine();
    if (answer?.Trim().Equals("s", StringComparison.OrdinalIgnoreCase) == true ||
        answer?.Trim().Equals("sim", StringComparison.OrdinalIgnoreCase) == true)
    {
        exists = false; // will recreate
    }
    else
    {
        exists = true;
        Console.WriteLine($"[Foundry] Agente '{agentName}' mantido.");
    }
}
catch (ClientResultException ex) when (ex.Status == 404)
{
    Console.WriteLine($"[Foundry] Agente '{agentName}' não encontrado. Será criado.");
}

if (!exists)
{
    // Code Interpreter não tem tipo público no SDK 1.2.x, então usamos BinaryContent
    var definitionJson = new
    {
        kind = "prompt",
        model = modelDeployment,
        instructions = instructions,
        tools = new object[]
        {
            new { type = "code_interpreter" }
        }
    };

    var bodyJson = JsonSerializer.Serialize(new { definition = definitionJson });
    var content = BinaryContent.Create(BinaryData.FromString(bodyJson));

    try
    {
        var result = await projectClient.Agents.CreateAgentVersionAsync(
            agentName,
            content);

        var responseJson = JsonDocument.Parse(result.GetRawResponse().Content.ToString());
        var version = responseJson.RootElement.TryGetProperty("version", out var vProp) ? vProp.GetString() : "?";
        Console.WriteLine($"[Foundry] Agente '{agentName}' criado/atualizado (v{version})");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[Foundry] Erro ao criar agente: {ex.Message}");
        return;
    }
}

// --- Chat interativo ---
ProjectConversation conversation = projectClient.OpenAI.Conversations.CreateProjectConversation();
Console.WriteLine($"[Foundry] Conversa criada: {conversation.Id}");

ProjectResponsesClient responseClient = projectClient.OpenAI.GetProjectResponsesClientForAgent(
    defaultAgent: agentName,
    defaultConversationId: conversation.Id);

Console.WriteLine();
Console.WriteLine("=== Chat com SalesAnalyst (digite 'sair' para terminar) ===");
Console.WriteLine();

while (true)
{
    Console.Write("Você: ");
    var input = Console.ReadLine();

    if (string.IsNullOrWhiteSpace(input) ||
        input.Equals("sair", StringComparison.OrdinalIgnoreCase))
        break;

    Console.Write("SalesAnalyst: ");
    try
    {
        ResponseResult response = responseClient.CreateResponse(input);
        var outputText = response.GetOutputText();
        if (!string.IsNullOrEmpty(outputText))
        {
            Console.WriteLine();
            Console.WriteLine(outputText);
        }
        else
        {
            Console.WriteLine();
            Console.WriteLine("[Sem texto de saída]");
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"\n[Erro] {ex.Message}");
    }

    Console.WriteLine();
}

Console.WriteLine("[Foundry] Chat finalizado.");
Console.WriteLine("[Foundry] O agente 'SalesAnalyst' permanece disponível no Foundry.");
