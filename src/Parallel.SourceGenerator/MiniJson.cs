using System.Globalization;
using System.Text;

namespace Ohirok.Parallel.SourceGenerator
{
    /// <summary>
    /// A small reader for <c>reqnroll.json</c>, which allows comments and trailing commas. An analyzer cannot rely on a
    /// JSON library being next to it, and only objects, strings and numbers are needed. Objects become dictionaries, arrays
    /// lists, numbers doubles; <see cref="TryParse"/> says false for text that is not JSON.
    /// </summary>
    internal static class MiniJson
    {
        public static bool TryParse(string text, out object? value)
        {
            var reader = new Reader(text);
            try
            {
                value = reader.ReadValue();
                reader.SkipTrivia();
                return reader.AtEnd;
            }
            catch (FormatException)
            {
                value = null;
                return false;
            }
        }

        sealed class Reader(string text)
        {
            int _position;

            public bool AtEnd => _position >= text.Length;

            public void SkipTrivia()
            {
                while (_position < text.Length)
                {
                    var c = text[_position];
                    if (char.IsWhiteSpace(c) || c == '﻿')
                        _position++;
                    else if (c == '/' && Peek(1) == '/')
                        while (_position < text.Length && text[_position] != '\n') _position++;
                    else if (c == '/' && Peek(1) == '*')
                    {
                        var end = text.IndexOf("*/", _position + 2, StringComparison.Ordinal);
                        if (end < 0) throw new FormatException("Unterminated comment.");
                        _position = end + 2;
                    }
                    else
                        return;
                }
            }

            char Peek(int offset) => _position + offset < text.Length ? text[_position + offset] : '\0';

            public object? ReadValue()
            {
                SkipTrivia();
                if (AtEnd) throw new FormatException("Unexpected end.");
                switch (text[_position])
                {
                    case '{': return ReadObject();
                    case '[': return ReadArray();
                    case '"': return ReadString();
                    default: return ReadLiteral();
                }
            }

            Dictionary<string, object?> ReadObject()
            {
                var result = new Dictionary<string, object?>();
                _position++;
                while (true)
                {
                    SkipTrivia();
                    if (Peek(0) == '}') { _position++; return result; }
                    var key = ReadString();
                    SkipTrivia();
                    Expect(':');
                    result[key] = ReadValue();
                    SkipTrivia();
                    if (Peek(0) == ',') _position++;
                    else if (Peek(0) != '}') throw new FormatException("Expected , or }.");
                }
            }

            List<object?> ReadArray()
            {
                var result = new List<object?>();
                _position++;
                while (true)
                {
                    SkipTrivia();
                    if (Peek(0) == ']') { _position++; return result; }
                    result.Add(ReadValue());
                    SkipTrivia();
                    if (Peek(0) == ',') _position++;
                    else if (Peek(0) != ']') throw new FormatException("Expected , or ].");
                }
            }

            string ReadString()
            {
                SkipTrivia();
                Expect('"');
                var builder = new StringBuilder();
                while (true)
                {
                    if (AtEnd) throw new FormatException("Unterminated string.");
                    var c = text[_position++];
                    if (c == '"') return builder.ToString();
                    if (c != '\\') { builder.Append(c); continue; }

                    if (AtEnd) throw new FormatException("Unterminated string.");
                    var escaped = text[_position++];
                    switch (escaped)
                    {
                        case 'n': builder.Append('\n'); break;
                        case 't': builder.Append('\t'); break;
                        case 'r': builder.Append('\r'); break;
                        case 'b': builder.Append('\b'); break;
                        case 'f': builder.Append('\f'); break;
                        case 'u':
                            if (_position + 4 > text.Length || !int.TryParse(text.Substring(_position, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
                                throw new FormatException("Bad escape.");
                            builder.Append((char)code);
                            _position += 4;
                            break;
                        default: builder.Append(escaped); break;
                    }
                }
            }

            object? ReadLiteral()
            {
                var start = _position;
                while (_position < text.Length && !char.IsWhiteSpace(text[_position]) && ",]}/".IndexOf(text[_position]) < 0)
                    _position++;
                var word = text.Substring(start, _position - start);
                switch (word)
                {
                    case "true": return true;
                    case "false": return false;
                    case "null": return null;
                }
                if (double.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)) return number;
                throw new FormatException("Unexpected " + word);
            }

            void Expect(char expected)
            {
                if (Peek(0) != expected) throw new FormatException("Expected " + expected);
                _position++;
            }
        }
    }
}
