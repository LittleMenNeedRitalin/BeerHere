using BeerHere.Domain.Trivia.Questions;

namespace BeerHere.Domain.Trivia;

/// <summary>All the questions, by category.</summary>
public static class TriviaBank
{
    public static IReadOnlyList<TriviaQuestion> Of(TriviaCategory category) => category switch
    {
        TriviaCategory.Geografi => GeografiQuestions.All,
        TriviaCategory.Noje => NojeQuestions.All,
        TriviaCategory.Historia => HistoriaQuestions.All,
        TriviaCategory.Kultur => KulturQuestions.All,
        TriviaCategory.Vetenskap => VetenskapQuestions.All,
        TriviaCategory.Sport => SportQuestions.All,
        _ => [],
    };

    public static string Name(TriviaCategory c) => c switch
    {
        TriviaCategory.Geografi => "Geografi",
        TriviaCategory.Noje => "Nöje",
        TriviaCategory.Historia => "Historia",
        TriviaCategory.Kultur => "Kultur",
        TriviaCategory.Vetenskap => "Vetenskap",
        _ => "Sport",
    };
}
