using System.Text;

namespace SmartClip.Features.TypeClipboard;

/// <summary>
/// Multi-language keyboard layout detector & converter (QWERTY ↔ Hebrew RTL,
/// Arabic RTL, Russian/Cyrillic LTR) plus Unicode BiDi/RTL detection.
/// Typing itself via KEYEVENTF_UNICODE supports all Unicode scripts worldwide;
/// this helper only offers optional mistyped-layout suggestions for user confirmation.
/// </summary>
internal static class KeyboardLayoutHelper
{
    private sealed record LayoutProfile(
        string Name,
        Dictionary<char, char> EnToNative,
        Dictionary<char, char> NativeToEn,
        Func<char, bool> IsNativeChar,
        HashSet<string> CommonWords,
        Func<string, bool>? HasInvalidNativeWord = null);

    private static readonly HashSet<char> HebrewFinalLetters = ['ך', 'ם', 'ן', 'ף', 'ץ'];

    private static readonly Dictionary<char, char> EnToHe = new()
    {
        ['t'] = 'א', ['c'] = 'ב', ['d'] = 'ג', ['s'] = 'ד', ['v'] = 'ה',
        ['u'] = 'ו', ['z'] = 'ז', ['j'] = 'ח', ['y'] = 'ט', ['h'] = 'י',
        ['f'] = 'כ', ['l'] = 'ך', ['k'] = 'ל', ['n'] = 'מ', ['o'] = 'ם',
        ['b'] = 'נ', ['i'] = 'ן', ['x'] = 'ס', ['g'] = 'ע', ['p'] = 'פ',
        [';'] = 'ף', ['m'] = 'צ', ['.'] = 'ץ', ['e'] = 'ק', ['r'] = 'ר',
        ['a'] = 'ש', [','] = 'ת', ['q'] = '/', ['w'] = '\'', ['/'] = '.',
        ['\''] = ','
    };

    private static readonly Dictionary<char, char> EnToAr = new()
    {
        ['q'] = 'ض', ['w'] = 'ص', ['e'] = 'ث', ['r'] = 'ق', ['t'] = 'ف',
        ['y'] = 'غ', ['u'] = 'ع', ['i'] = 'ه', ['o'] = 'خ', ['p'] = 'ح',
        ['['] = 'ج', [']'] = 'د', ['a'] = 'ش', ['s'] = 'س', ['d'] = 'ي',
        ['f'] = 'ب', ['g'] = 'ل', ['h'] = 'ا', ['j'] = 'ت', ['k'] = 'ن',
        ['l'] = 'م', [';'] = 'ك', ['\''] = 'ط', ['z'] = 'ئ', ['x'] = 'ء',
        ['c'] = 'ؤ', ['v'] = 'ر', ['b'] = 'ل', ['n'] = 'ى', ['m'] = 'ة',
        [','] = 'و', ['.'] = 'ز', ['/'] = 'ظ'
    };

    private static readonly Dictionary<char, char> EnToRu = new()
    {
        ['q'] = 'й', ['w'] = 'ц', ['e'] = 'у', ['r'] = 'к', ['t'] = 'е',
        ['y'] = 'н', ['u'] = 'г', ['i'] = 'ш', ['o'] = 'щ', ['p'] = 'з',
        ['['] = 'х', [']'] = 'ъ', ['a'] = 'ф', ['s'] = 'ы', ['d'] = 'в',
        ['f'] = 'а', ['g'] = 'п', ['h'] = 'р', ['j'] = 'о', ['k'] = 'л',
        ['l'] = 'д', [';'] = 'ж', ['\''] = 'э', ['z'] = 'я', ['x'] = 'ч',
        ['c'] = 'с', ['v'] = 'м', ['b'] = 'и', ['n'] = 'т', ['m'] = 'ь',
        [','] = 'б', ['.'] = 'ю', ['/'] = '.'
    };

    private static readonly List<LayoutProfile> Layouts =
    [
        new LayoutProfile(
            "Hebrew",
            EnToHe,
            BuildReverse(EnToHe),
            IsHebrewLetter,
            new HashSet<string>(StringComparer.Ordinal)
            {
                "שלום", "עולם", "אני", "אתה", "את", "הוא", "היא", "אנחנו", "אתם", "הם",
                "לא", "כן", "זה", "זאת", "אבל", "גם", "רק", "עוד", "כל", "מה", "מי",
                "איפה", "מתי", "למה", "איך", "כמה", "טוב", "תודה", "בבקשה", "סליחה",
                "בוקר", "ערב", "לילה", "היום", "מחר", "אתמול", "עכשיו", "כאן", "שם",
                "יש", "אין", "היה", "יהיה", "אפשר", "צריך", "רוצה", "יודע", "חושב",
                "בסדר", "מעולה", "נכון", "בדיקה", "הודעה", "קובץ", "מחשב", "סיסמה"
            },
            HasInvalidHebrewFinalLetter),

        new LayoutProfile(
            "Arabic",
            EnToAr,
            BuildReverse(EnToAr),
            IsArabicLetter,
            new HashSet<string>(StringComparer.Ordinal)
            {
                "مرحبا", "اهلا", "شكرا", "نعم", "كيف", "حالك", "اليوم", "صباح", "مساء",
                "هذا", "هذه", "من", "في", "على", "الى", "مع", "عن", "كل", "جدا", "الخير"
            }),

        new LayoutProfile(
            "Russian",
            EnToRu,
            BuildReverse(EnToRu),
            IsCyrillicLetter,
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "привет", "мир", "спасибо", "да", "нет", "как", "дела", "хорошо", "сегодня",
                "завтра", "работа", "дом", "время", "человек", "можно", "нужно", "пожалуйста",
                "проверка", "пароль", "файл", "текст", "окно", "приложение"
            })
    ];

    private static readonly HashSet<string> CommonEnglishWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "and", "for", "that", "this", "with", "from", "have", "not", "are",
        "you", "was", "but", "all", "can", "had", "her", "one", "our", "out",
        "hello", "world", "test", "git", "push", "pull", "main", "commit", "status",
        "login", "admin", "password", "user", "email", "http", "https", "true", "false",
        "null", "void", "class", "public", "private", "return", "import", "export",
        "docker", "build", "start", "stop", "run", "exit", "help", "about", "settings"
    };

    /// <summary>
    /// Detects whether text starts with a Right-To-Left script character (Hebrew, Arabic, Syriac, Thaana, etc.).
    /// </summary>
    public static bool IsRtlText(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return false;

        foreach (char c in text)
        {
            if (char.IsWhiteSpace(c) || char.IsPunctuation(c) || char.IsDigit(c) || char.IsSymbol(c))
                continue;

            return IsRtlChar(c);
        }

        return false;
    }

    public static bool IsRtlChar(char c) =>
        c is (>= '\u0590' and <= '\u05FF')  // Hebrew
          or (>= '\u0600' and <= '\u06FF')  // Arabic
          or (>= '\u0700' and <= '\u074F')  // Syriac
          or (>= '\u0750' and <= '\u077F')  // Arabic Supplement
          or (>= '\u0780' and <= '\u07BF')  // Thaana
          or (>= '\u08A0' and <= '\u08FF')  // Arabic Extended
          or (>= '\uFB1D' and <= '\uFDFF')  // Hebrew/Arabic Presentation Forms
          or (>= '\uFE70' and <= '\uFEFF'); // Arabic Presentation Forms-B

    public static bool TrySuggestLayoutFix(string text, out string suggestedText)
    {
        suggestedText = string.Empty;

        if (string.IsNullOrWhiteSpace(text) || text.Length < 2 || text.Length > 160)
            return false;

        string trimmed = text.Trim();

        // Skip URLs, emails, and file paths
        if (trimmed.Contains("://", StringComparison.Ordinal) ||
            trimmed.Contains('@') ||
            trimmed.Contains('\\') ||
            trimmed.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        int latinChars = 0;
        foreach (char c in trimmed)
        {
            if (c is >= 'a' and <= 'z' or >= 'A' and <= 'Z')
                latinChars++;
        }

        // Case 1: Native non-Latin text (Hebrew / Arabic / Russian) mistyped instead of English
        if (latinChars == 0)
        {
            foreach (LayoutProfile layout in Layouts)
            {
                int nativeCount = trimmed.Count(layout.IsNativeChar);
                if (nativeCount < 2)
                    continue;

                string converted = ConvertText(trimmed, layout.NativeToEn);
                if (string.Equals(converted, trimmed, StringComparison.Ordinal))
                    continue;

                string[] nativeWords = SplitWords(trimmed);
                string[] enWords = SplitWords(converted);

                bool hasInvalidNative = layout.HasInvalidNativeWord is not null &&
                                        nativeWords.Any(layout.HasInvalidNativeWord);
                bool hasCommonNative = nativeWords.Any(layout.CommonWords.Contains);
                bool hasCommonEn = enWords.Any(CommonEnglishWords.Contains);

                if (hasInvalidNative || (!hasCommonNative && hasCommonEn))
                {
                    suggestedText = converted;
                    return true;
                }
            }

            return false;
        }

        // Case 2: Latin QWERTY text mistyped instead of Hebrew / Arabic / Russian
        if (latinChars >= 2 && !trimmed.Any(c => !char.IsAscii(c)))
        {
            string[] enWords = SplitWords(trimmed);
            if (enWords.Any(CommonEnglishWords.Contains))
                return false;

            foreach (LayoutProfile layout in Layouts)
            {
                string converted = ConvertText(trimmed, layout.EnToNative);
                if (string.Equals(converted, trimmed, StringComparison.Ordinal))
                    continue;

                string[] nativeWords = SplitWords(converted);

                if (layout.HasInvalidNativeWord is not null && nativeWords.Any(layout.HasInvalidNativeWord))
                    continue;

                if (nativeWords.Any(layout.CommonWords.Contains))
                {
                    suggestedText = converted;
                    return true;
                }

                // Embedded punctuation inside words mapped to Hebrew letters (e.g. "t,v" -> "אתה")
                if (layout.Name == "Hebrew" && enWords.Any(HasEmbeddedHebrewPunctuation))
                {
                    suggestedText = converted;
                    return true;
                }
            }
        }

        return false;
    }

    private static bool HasInvalidHebrewFinalLetter(string word)
    {
        for (int i = 0; i < word.Length - 1; i++)
        {
            if (HebrewFinalLetters.Contains(word[i]))
                return true;
        }
        return false;
    }

    private static bool HasEmbeddedHebrewPunctuation(string word)
    {
        if (word.Length < 3)
            return false;

        for (int i = 1; i < word.Length - 1; i++)
        {
            if (word[i] is ',' or ';')
                return true;
        }
        return false;
    }

    private static string ConvertText(string input, Dictionary<char, char> map)
    {
        var sb = new StringBuilder(input.Length);
        foreach (char c in input)
        {
            char key = char.ToLowerInvariant(c);
            sb.Append(map.TryGetValue(key, out char mapped) ? mapped : c);
        }
        return sb.ToString();
    }

    private static Dictionary<char, char> BuildReverse(Dictionary<char, char> map) =>
        map.GroupBy(kv => kv.Value).ToDictionary(g => g.Key, g => g.First().Key);

    private static string[] SplitWords(string text) =>
        text.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);

    private static bool IsHebrewLetter(char c) => c is >= '\u05D0' and <= '\u05EA';
    private static bool IsArabicLetter(char c) => c is >= '\u0621' and <= '\u064A';
    private static bool IsCyrillicLetter(char c) => c is (>= '\u0410' and <= '\u044F') or 'ё' or 'Ё';
}
