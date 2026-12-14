using System.Text.Json;
using Anthropic;
using Anthropic.Models.Messages;

namespace BeerHere.Quiz;

/// <summary>
/// The quiz helper for hosts: Claude drafts or revises a whole quiz from a short brief, and the host reads it through and edits it in the editor.
/// The key stays on the server (<c>Anthropic:ApiKey</c> or the ANTHROPIC_API_KEY variable) and is never sent to the browser.
/// Claude cannot look songs up on Spotify, so it only suggests "artist – title" as a hint; the host pastes the Spotify link.
/// </summary>
public sealed class QuizAssistant(Microsoft.Extensions.Configuration.IConfiguration configuration, Microsoft.Extensions.Logging.ILogger<QuizAssistant> logger)
{
    private const string Model = "claude-opus-5-5";

    /// <summary>The key, whatever the setting is called: Anthropic:ApiKey, the ANTHROPIC_API_KEY variable, or any setting (user secrets, .env) whose value looks like an Anthropic key.</summary>
    private string? Key =>
        configuration["Anthropic:ApiKey"] is { Length: > 0 } k ? k.Trim()
        : Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY") is { Length: > 0 } e ? e.Trim()
        : configuration.AsEnumerable().Select(x => x.Value?.Trim()).FirstOrDefault(v => v is not null && v.StartsWith("sk-ant-", StringComparison.Ordinal));

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Key);

    private static readonly string SystemPrompt = Template.Replace("{EXAMPLES}", Examples());

    private static string Examples() => string.Join("\n          ", QuizData.Builtin.Rounds.Take(6).Select(r =>
    {
        var q = QuizData.Builtin.Questions.First(x => x.Round == r.Number);
        return $"Runda \"{r.Title}\" ({r.Help}) - fråga \"{q.Ask}\", svar \"{q.Answer}\", godkända: {string.Join('/', q.Accepted.Take(3))}";
    }));

    private const string Template = """
        Du hjälper en quizvärd att skapa quiz till en pubkväll bland vänner. Svara alltid på svenska (frågor, rundor och hjälptexter), men låttitlar och artistnamn behåller sin originalstavning.
        Regler:
        - Gör roliga, tydliga frågor med en korrekt rätt svar. Blanda svårighetsgrad om inget annat önskas. Håll frågorna korta.
        - "ask" är vad deltagarna får se (till exempel "Artist / band", "Låttitel", "Vilken film?"). För musikfrågor spelas låten upp av värden, så frågan är oftast bara vad de ska svara.
        - "answer" är det snygga rätta svaret som värden ser. "accepted" är kortformer och vanliga stavningar som ska räknas rätt, i gemener och utan skiljetecken och accenter (till exempel "wu tang clan", "wutang"). Ta med viktiga alternativ men inga som kan ge fel rätt.
        - "hint" fylls i för musikfrågor med förslaget "Artist – Låttitel" så att värden vet vilken låt som ska läggas till. Hitta aldrig på Spotify-länkar eller id:n. Lämna "hint" tom om frågan inte har musik.
        - "round" är rundans nummer (börjar på 1) och ska finnas bland rundorna.
        - "points" är normalt 1, högst 5.
        - Om användaren inte anger antal: 5 rundor med 6 frågor. Samma runda ska ha samma sorts fråga hela vägen och en hjälptext som förklarar vad lagen ska skriva.
        - Så här ser bra frågor ut (stilexempel från ett riktigt quiz, hitta på egna):
          {EXAMPLES}
        - Om användaren skickar med ett befintligt quiz: ändra det efter önskemålet och returnera hela quizet, inte bara ändringarna. Behåll det som inte ska ändras.
        - Hitta inte på fakta. Är du osäker på ett svar, välj en annan fråga.
        """;

    private static readonly Dictionary<string, JsonElement> Schema = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>("""
        {
          "type": "object",
          "properties": {
            "title": { "type": "string" },
            "rounds": { "type": "array", "items": { "type": "object", "properties": { "title": { "type": "string" }, "help": { "type": "string" } }, "required": ["title", "help"], "additionalProperties": false } },
            "questions": { "type": "array", "items": { "type": "object", "properties": {
                "round": { "type": "integer" }, "ask": { "type": "string" }, "answer": { "type": "string" },
                "accepted": { "type": "array", "items": { "type": "string" } }, "hint": { "type": "string" }, "points": { "type": "integer" } },
              "required": ["round", "ask", "answer", "accepted", "hint", "points"], "additionalProperties": false } }
          },
          "required": ["title", "rounds", "questions"],
          "additionalProperties": false
        }
        """)!;

    private sealed record Draft(string Title, List<DraftRound> Rounds, List<DraftQuestion> Questions);
    private sealed record DraftRound(string Title, string Help);
    private sealed record DraftQuestion(int Round, string Ask, string Answer, List<string> Accepted, string Hint, int Points);

    /// <summary>Drafts a quiz from the brief, or changes <paramref name="current"/> as asked. The result is a draft that the host still reviews; it keeps the id and the tracks of <paramref name="current"/> where the questions are unchanged.</summary>
    public async Task<QuizDefinition> DraftAsync(string brief, QuizDefinition? current, CancellationToken ct = default)
    {
        if (!IsConfigured) throw new InvalidOperationException("Quiz-hjälpen är inte påslagen: Anthropic-nyckeln saknas på servern.");
        brief = brief.Trim();
        if (brief.Length < 3) throw new ArgumentException("Beskriv vad du vill ha.");
        if (brief.Length > 2000) brief = brief[..2000];

        var user = current is null
            ? brief
            : $"Befintligt quiz (JSON):\n{JsonSerializer.Serialize(ToDraft(current))}\n\nÖnskemål: {brief}";

        AnthropicClient client = new() { ApiKey = Key };
        Message response;
        try
        {
            response = await client.Messages.Create(new MessageCreateParams
            {
                Model = Model,
                MaxTokens = 16000,
                System = SystemPrompt,
                OutputConfig = new OutputConfig { Effort = Effort.Low, Format = new JsonOutputFormat { Schema = Schema } },
                Messages = [new UserMessageParam { Content = user }],
            }, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The quiz helper request failed");
            var detail = ex.Message.Length > 400 ? ex.Message[..400] : ex.Message;
            throw new InvalidOperationException($"Quiz-hjälpen fick fel från Claude ({ex.GetType().Name}): {detail}");
        }

        var text = string.Concat(response.Content.Select(b => b.Value).OfType<TextBlock>().Select(t => t.Text));
        Draft? draft;
        try { draft = JsonSerializer.Deserialize<Draft>(text, new JsonSerializerOptions(JsonSerializerDefaults.Web)); }
        catch (JsonException ex) { logger.LogWarning(ex, "The quiz helper returned something that is not a quiz"); draft = null; }
        if (draft is null || draft.Questions.Count == 0) throw new InvalidOperationException("Jag fick inget quiz tillbaka. Prova att formulera om önskemålet.");

        return FromDraft(draft, current);
    }

    private static Draft ToDraft(QuizDefinition q) => new(q.Title,
        q.Rounds.Select(r => new DraftRound(r.Title, r.Help)).ToList(),
        q.Questions.Select(x => new DraftQuestion(x.Round, x.Ask, x.Answer, x.Accepted.ToList(), x.Hint ?? "", x.Points)).ToList());

    private static QuizDefinition FromDraft(Draft d, QuizDefinition? current)
    {
        var rounds = d.Rounds.Select((r, i) => new QuizRound(i + 1, r.Title, r.Help)).ToArray();
        if (rounds.Length == 0) rounds = [new QuizRound(1, "Runda 1", "")];
        var oldByKey = current?.Questions.ToLookup(q => (q.Ask + "|" + q.Answer).ToLowerInvariant()) ?? Enumerable.Empty<QuizQuestion>().ToLookup(_ => "");
        var questions = d.Questions.Select((q, i) =>
        {
            var tracks = oldByKey[(q.Ask + "|" + q.Answer).ToLowerInvariant()].FirstOrDefault()?.Tracks ?? [];   // keep the music of a question that was not changed
            return new QuizQuestion(i + 1, Math.Clamp(q.Round, 1, rounds.Length), q.Ask, q.Answer, q.Accepted.ToArray(), tracks, Math.Clamp(q.Points, 1, 5), null, string.IsNullOrWhiteSpace(q.Hint) ? null : q.Hint);
        }).ToArray();
        return QuizLibrary.Tidy(new QuizDefinition(current?.Id ?? QuizLibrary.NewId(), string.IsNullOrWhiteSpace(d.Title) ? current?.Title ?? "Nytt quiz" : d.Title, current?.Author, rounds, questions));
    }
}
