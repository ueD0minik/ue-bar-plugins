// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Dominik Poschinger

using System.Text;

namespace UeBar.Plugins.Bibliothek;

/// <summary>
/// Words for the search: lower case, umlauts and their spellings the same (Rückstellung = Rueckstellung), a light stem
/// (Rückstellungen = Rückstellung), no filler words. German first, good enough for English.
/// </summary>
internal static class Words
{
    private static readonly HashSet<string> Stop = new(
        ("aber alle allem allen aller alles als also am an ander andere anderen anderer anderes auch auf aus bei beim bin bis bist da dabei dadurch dafuer dagegen daher "
        + "damit danach dann daran darauf daraus darf darin darueber das dass dazu dein deine dem den denn der deren des deshalb dessen die dies diese diesem diesen "
        + "dieser dieses doch dort du durch ein eine einem einen einer eines einige einigen er es etwa etwas euch euer fuer gegen gibt haben hat hatte hatten hier hin "
        + "hinter ich ihm ihn ihnen ihr ihre ihrem ihren ihrer im in indem ins ist ja je jede jedem jeden jeder jedes jedoch kann kannst kein keine keinem keinen "
        + "keiner koennen koennte man mehr mein meine mich mir mit muss muessen nach naechste nicht nichts noch nun nur ob oder ohne sehr sein seine seinem seinen "
        + "seiner seit sich sie sind so sogar solche soll sollen sollte sondern sonst sowie ueber um und uns unser unter usw viel vom von vor waehrend waere war waren warum was "
        + "weil welche welchem welchen welcher welches wenn wer werde werden wie wieder will wir wird wirst wo wobei wurde wurden zu zum zur zwar zwischen bzw zb dh vgl siehe "
        + "bitte danke erklaere erklaer erklaeren nenne sag sage zeig zeige mach mache macht machen gib geht heisst bedeutet frage antwort hallo "
        + "the a an and or of to in on for with is are was were be been it its this that these those as at by from what which who how why when where do does did can could "
        + "should would will not no if then than so such there their they you your my me we our i he she his her has have had please explain tell give about").Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Select(Fold), StringComparer.Ordinal);

    /// <summary>The words of a text as written, with their stems (no filler words, no single letters).</summary>
    public static IEnumerable<(string Word, string Stem)> Of(string text)
    {
        var start = -1;
        for (var i = 0; i <= text.Length; i++)
        {
            if (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '\u00AD'))
            {
                start = start < 0 ? i : start;
                continue;
            }

            if (start >= 0)
            {
                var word = text[start..i].Replace("\u00AD", "", StringComparison.Ordinal);
                start = -1;
                var folded = Fold(word);
                if (folded.Length > 1 && folded.Length <= 60 && !Stop.Contains(folded))
                {
                    yield return (word, Stem(folded));
                }
            }
        }
    }

    public static IEnumerable<string> Stems(string text) => Of(text).Select(w => w.Stem);

    /// <summary>Lower case; ä/ae → a, ö/oe → o, ü/ue → u, ß → ss (both sides the same way, so it never has to be right).</summary>
    internal static string Fold(string word)
    {
        var text = new StringBuilder(word.Length + 2);
        foreach (var c in word.Normalize(NormalizationForm.FormC).ToLowerInvariant())
        {
            switch (c)
            {
                case 'ä' or 'à' or 'á' or 'â':
                    text.Append('a');
                    break;
                case 'ö' or 'ó' or 'ô':
                    text.Append('o');
                    break;
                case 'ü' or 'ú' or 'û':
                    text.Append('u');
                    break;
                case 'é' or 'è' or 'ê':
                    text.Append('e');
                    break;
                case 'ß':
                    text.Append("ss");
                    break;
                case 'e' when text.Length > 0 && text[^1] is 'a' or 'o' or 'u':
                    break; // ae, oe, ue
                default:
                    text.Append(c);
                    break;
            }
        }

        return text.ToString();
    }

    /// <summary>Cuts endings of nouns, verbs and adjectives, never below four letters; numbers stay.</summary>
    internal static string Stem(string folded)
    {
        var word = folded;
        if (word.Any(char.IsDigit))
        {
            return word;
        }

        while (word.Length > 4)
        {
            if (word.Length > 6 && (word.EndsWith("em", StringComparison.Ordinal) || word.EndsWith("er", StringComparison.Ordinal) || word.EndsWith("nd", StringComparison.Ordinal)))
            {
                word = word[..^2];
            }
            else if (word[^1] is 'e' or 's' or 'n' or 't')
            {
                word = word[..^1];
            }
            else
            {
                break;
            }
        }

        return word;
    }
}
