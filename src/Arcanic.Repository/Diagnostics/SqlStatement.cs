using System.Text;

namespace Arcanic.Repository.Diagnostics;

/// <summary>
/// What a SQL span shows of a command, read in one pass over its text: the operation (<c>db.operation.name</c>), the
/// first table it names (<c>db.collection.name</c>) and the text with its values left out (<c>db.query.text</c>).
/// </summary>
/// <remarks>
/// <para>
/// Values in the text itself are replaced with <c>?</c>, as OpenTelemetry's database conventions ask: string literals
/// (<c>'Ada'</c>, <c>N'Ada'</c>, PostgreSQL's <c>$$Ada$$</c>), numbers and hexadecimal literals. Comments, which can
/// hold anything, are dropped. Parameters (<c>@name</c>, <c>:name</c>, <c>$1</c>, <c>?</c>) are kept: their values
/// aren't in the text. Identifiers, quoted (<c>"Order"</c>, <c>[Order]</c>, <c>`Order`</c>) or not, are kept too.
/// </para>
/// <para>
/// A scanner, not a parser: it knows the tokens every dialect shares, plus MySQL's (backslash escapes,
/// double-quoted strings and <c>#</c> comments) when the connection is MySQL's. The table is the first name after
/// <c>FROM</c>, <c>INTO</c>, <c>JOIN</c> or <c>UPDATE</c>, without its quotes (<c>"dbo"."Order"</c> gives
/// <c>dbo.Order</c>). When it can't tell, the span gets less, never a value.
/// </para>
/// </remarks>
/// <param name="Operation">The command's first keyword, when it's one of the single operations the conventions name.</param>
/// <param name="Collection">The first table the command names, or <see langword="null"/>.</param>
/// <param name="QueryText">The command's text, without its values and comments.</param>
internal readonly record struct SqlStatement(string? Operation, string? Collection, string QueryText)
{
    private static readonly string[] Operations = ["SELECT", "INSERT", "UPDATE", "DELETE", "MERGE"];

    // The words after which a table's name comes.
    private static readonly string[] CollectionKeywords = ["FROM", "INTO", "JOIN", "UPDATE"];

    // The words between UPDATE and the table: UPDATE OR REPLACE t (SQLite), UPDATE ONLY t (PostgreSQL),
    // UPDATE LOW_PRIORITY IGNORE t (MySQL).
    private static readonly string[] UpdateModifiers = ["OR", "ROLLBACK", "ABORT", "REPLACE", "FAIL", "IGNORE", "ONLY", "LOW_PRIORITY"];

    /// <summary>
    /// Reads <paramref name="sql"/>.
    /// </summary>
    /// <param name="sql">The command's text.</param>
    /// <param name="systemName">
    /// The database's <c>db.system.name</c>. With <c>mysql</c>, MySQL's default syntax applies: a backslash escapes a
    /// character in a string, <c>"Ada"</c> is a string rather than a name, and <c>#</c> starts a comment.
    /// </param>
    /// <returns>Its operation, table and text without values. The text is <paramref name="sql"/> itself when there's nothing to leave out.</returns>
    public static SqlStatement Parse(string sql, string? systemName = null)
    {
        var mySql = systemName == "mysql";

        StringBuilder? sanitized = null; // created at the first value or comment
        var copied = 0; // sql[copied..] isn't in sanitized yet

        string? operation = null;
        string? collection = null;
        var atFirstToken = true;
        var expectCollection = false;
        var afterUpdate = false;

        // Parentheses: a table name only counts at the statement's level or a subquery's, not in EXTRACT(YEAR FROM date).
        var depth = 0;
        var queryLevels = 1UL; // bit n: level n is a query (level 0, or a parenthesis opened by SELECT)
        var atLevelStart = false;

        var index = 0;
        while (index < sql.Length)
        {
            var c = sql[index];

            if (char.IsWhiteSpace(c))
            {
                index++;
                continue;
            }

            if ((c == '-' && At(sql, index + 1) == '-') || (mySql && c == '#'))
            {
                var end = sql.IndexOf('\n', index);
                Replace(index, end < 0 ? sql.Length : end, CommentReplacement(index));
                index = end < 0 ? sql.Length : end;
                continue;
            }

            if (c == '/' && At(sql, index + 1) == '*')
            {
                var close = sql.IndexOf("*/", index + 2, StringComparison.Ordinal);
                var end = close < 0 ? sql.Length : close + 2;
                Replace(index, end, CommentReplacement(index));
                index = end;
                continue;
            }

            if (c == '\'' || (mySql && c == '"'))
            {
                index = ReplaceValue(index, EndOfString(sql, index, backslashEscapes: mySql));
                continue;
            }

            if (c == '$')
            {
                if (char.IsAsciiDigit(At(sql, index + 1)))
                {
                    // A positional parameter: $1.
                    index++;
                    while (char.IsAsciiDigit(At(sql, index)))
                    {
                        index++;
                    }

                    EndToken();
                    continue;
                }

                if (TryEndOfDollarQuoted(sql, index, out var end))
                {
                    index = ReplaceValue(index, end);
                    continue;
                }

                index++;
                EndToken();
                continue;
            }

            if (char.IsAsciiDigit(c) || (c == '.' && char.IsAsciiDigit(At(sql, index + 1))))
            {
                // A number: 42, 4.2, .5, 1e5, 0x2A.
                var end = index + 1;
                while (char.IsAsciiLetterOrDigit(At(sql, end)) || At(sql, end) == '.')
                {
                    end++;
                }

                index = ReplaceValue(index, end);
                continue;
            }

            if (IsNameStart(c) || IsQuote(c))
            {
                var end = EndOfName(sql, index, out var name);

                // A prefixed string literal: N'Ada', X'2A', B'101', and PostgreSQL's E'it\'s', whose backslash escapes.
                if (end == index + 1 && At(sql, end) == '\'' && c is 'N' or 'n' or 'E' or 'e' or 'X' or 'x' or 'B' or 'b')
                {
                    index = ReplaceValue(index, EndOfString(sql, end, backslashEscapes: mySql || c is 'E' or 'e'));
                    continue;
                }

                var quoted = IsQuote(c);
                if (atLevelStart)
                {
                    atLevelStart = false;
                    if (!quoted && depth < 64 && string.Equals(name, "SELECT", StringComparison.OrdinalIgnoreCase))
                    {
                        queryLevels |= 1UL << depth;
                    }
                }

                if (atFirstToken)
                {
                    atFirstToken = false;
                    operation = quoted ? null : Find(Operations, name);
                    afterUpdate = expectCollection = operation == "UPDATE";
                }
                else if (expectCollection)
                {
                    if (!(afterUpdate && !quoted && Find(UpdateModifiers, name) is not null))
                    {
                        collection ??= name;
                        expectCollection = afterUpdate = false;
                    }
                }
                else if (!quoted && IsQueryLevel() && Find(CollectionKeywords, name) is not null)
                {
                    expectCollection = true;
                }

                index = end;
                continue;
            }

            // Anything else: an operator, a parenthesis (FROM (SELECT ...): the table is in the subquery), a comma.
            index++;
            EndToken();

            if (c == '(')
            {
                depth++;
                if (depth < 64)
                {
                    queryLevels &= ~(1UL << depth);
                }

                atLevelStart = true;
            }
            else if (c == ')' && depth > 0)
            {
                depth--;
            }
        }

        var queryText = sanitized is null ? sql : sanitized.Append(sql, copied, sql.Length - copied).ToString();
        return new SqlStatement(operation, collection, queryText);

        void Replace(int start, int end, string replacement)
        {
            sanitized ??= new StringBuilder(sql.Length);
            sanitized.Append(sql, copied, start - copied).Append(replacement);
            copied = end;
        }

        int ReplaceValue(int start, int end)
        {
            Replace(start, end, "?");
            EndToken();
            return end;
        }

        void EndToken()
        {
            atFirstToken = false;
            atLevelStart = false;
            expectCollection = afterUpdate = false;
        }

        bool IsQueryLevel() => depth < 64 && ((queryLevels >> depth) & 1) == 1;

        // A comment between two tokens still separates them; one after a space just goes.
        string CommentReplacement(int start) =>
            start == 0 || char.IsWhiteSpace(sql[start - 1]) ? string.Empty : " ";
    }

    private static char At(string sql, int index) => index < sql.Length ? sql[index] : '\0';

    private static bool IsNameStart(char c) => char.IsLetter(c) || c is '_' or '@' or '#' or ':';

    private static bool IsNamePart(char c) => char.IsLetterOrDigit(c) || c is '_' or '@' or '#' or '$';

    private static bool IsQuote(char c) => c is '"' or '[' or '`';

    private static string? Find(string[] words, string word)
    {
        foreach (var candidate in words)
        {
            if (string.Equals(candidate, word, StringComparison.OrdinalIgnoreCase))
            {
                return candidate;
            }
        }

        return null;
    }

    // The end of the string literal opened by the quote at start; a doubled quote is an escaped one, and so is a
    // backslash and the character after it with backslashEscapes (MySQL, PostgreSQL's E''). An unclosed literal runs
    // to the end.
    private static int EndOfString(string sql, int start, bool backslashEscapes)
    {
        var quote = sql[start];
        var index = start + 1;
        while (index < sql.Length)
        {
            if (backslashEscapes && sql[index] == '\\')
            {
                index += 2;
                continue;
            }

            if (sql[index] == quote)
            {
                if (At(sql, index + 1) != quote)
                {
                    return index + 1;
                }

                index++;
            }

            index++;
        }

        return sql.Length;
    }

    // PostgreSQL's dollar-quoted string: $$...$$ or $tag$...$tag$.
    private static bool TryEndOfDollarQuoted(string sql, int start, out int end)
    {
        var index = start + 1;
        while (char.IsAsciiLetter(At(sql, index)) || At(sql, index) == '_')
        {
            index++;
        }

        if (At(sql, index) != '$')
        {
            end = start;
            return false;
        }

        var tag = sql.Substring(start, index - start + 1);
        var close = sql.IndexOf(tag, index + 1, StringComparison.Ordinal);
        end = close < 0 ? sql.Length : close + tag.Length;
        return true;
    }

    // The end of the name at start, and the name without its quotes, all its parts: dbo.Order, "dbo"."Order", [dbo].[Order].
    private static int EndOfName(string sql, int start, out string name)
    {
        var builder = new StringBuilder();
        var index = start;

        while (true)
        {
            var c = At(sql, index);
            if (IsQuote(c))
            {
                var close = c == '[' ? ']' : c;
                var end = sql.IndexOf(close, index + 1);
                end = end < 0 ? sql.Length : end;
                builder.Append(sql, index + 1, end - index - 1);
                index = Math.Min(end + 1, sql.Length);
            }
            else
            {
                var end = index + 1;
                while (IsNamePart(At(sql, end)))
                {
                    end++;
                }

                builder.Append(sql, index, end - index);
                index = end;
            }

            var next = At(sql, index + 1);
            if (At(sql, index) != '.' || !(IsNameStart(next) || IsQuote(next)))
            {
                name = builder.ToString();
                return index;
            }

            builder.Append('.');
            index++;
        }
    }
}
