namespace BeerHere.Domain.Trivia;

/// <summary>The six colours of the board.</summary>
public enum TriviaCategory { Geografi, Noje, Historia, Kultur, Vetenskap, Sport }

/// <summary>A multiple-choice question: the right answer and three wrong ones. The game shuffles the four before showing them.</summary>
public sealed record TriviaQuestion(string Text, string Right, string Wrong1, string Wrong2, string Wrong3)
{
    public IReadOnlyList<string> Options => [Right, Wrong1, Wrong2, Wrong3];
}
