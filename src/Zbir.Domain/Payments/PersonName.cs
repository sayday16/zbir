using System.Text;

namespace Zbir.Domain.Payments;

public sealed class PersonName
{
    private const int MinFullNameWords = 2;
    private const int MinSimilarWordLength = 3;
    private const string IgnoredCharacters = "'’ʼ`′ьъ";
    private const string CyrillicLetters = "абвгґдеєжзиіїйклмнопрстуфхцчшщюяёыэ";
    private const string LatinSpellings =
        "a b v h g d e ie zh z i i i i k l m n o p r s t u f kh ts ch sh shch iu ia io i e";

    private static readonly Dictionary<char, string> CyrillicToLatin =
        CyrillicLetters.Zip(LatinSpellings.Split(' ')).ToDictionary(pair => pair.First, pair => pair.Second);

    private readonly string[] _words;
    private readonly bool _hasOnlyLetters;

    private PersonName(string[] words, bool hasOnlyLetters)
    {
        _words = words;
        _hasOnlyLetters = hasOnlyLetters;
    }

    public static PersonName Parse(string text)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        var hasOnlyLetters = true;

        foreach (var character in text.Normalize(NormalizationForm.FormC).ToLowerInvariant())
        {
            if (char.IsWhiteSpace(character) || character == '-')
            {
                CompleteWord();
            }
            else if (Transliterate(character) is { } latin)
            {
                word.Append(latin);
            }
            else if (!IgnoredCharacters.Contains(character))
            {
                hasOnlyLetters = false;
                CompleteWord();
            }
        }

        CompleteWord();

        return new PersonName([.. words.Order(StringComparer.Ordinal)], hasOnlyLetters);

        void CompleteWord()
        {
            if (word.Length > 0)
            {
                words.Add(UnifySpelling(word.ToString()));
                word.Clear();
            }
        }
    }

    public bool IsFullName => _hasOnlyLetters && _words.Length >= MinFullNameWords;

    public bool IsSameFullName(PersonName other) =>
        IsFullName
        && other._hasOnlyLetters
        && _words.SequenceEqual(other._words, StringComparer.Ordinal);

    public bool SharesWordWith(PersonName other) =>
        _words.Where(word => word.Length >= MinSimilarWordLength).Intersect(other._words).Any();

    private static string? Transliterate(char character)
    {
        if (CyrillicToLatin.TryGetValue(character, out var latin))
        {
            return latin;
        }

        if (!char.IsLetter(character))
        {
            return null;
        }

        var baseCharacter = character.ToString().Normalize(NormalizationForm.FormD)[0];

        return char.IsAsciiLetterLower(baseCharacter) ? baseCharacter.ToString() : null;
    }

    private static string UnifySpelling(string word)
    {
        var unified = word.Replace("zgh", "zh").Replace('y', 'i').Replace('j', 'i');

        while (unified.Contains("ii", StringComparison.Ordinal))
        {
            unified = unified.Replace("ii", "i");
        }

        return unified;
    }
}
