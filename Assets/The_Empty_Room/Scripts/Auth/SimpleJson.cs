using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace TER.Auth
{
    /// <summary>
    /// Minimal zero-dependency JSON parser for flexible backend REST payloads
    /// (supports nested objects, arrays, case-insensitive property lookup, and ApiResponse envelopes).
    /// </summary>
    public static class SimpleJson
    {
        public static object Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            var parser = new Parser(json);
            return parser.ParseValue();
        }

        public static Dictionary<string, object> ParseObject(string json)
        {
            return Parse(json) as Dictionary<string, object>;
        }

        public static bool TryGetValue(Dictionary<string, object> obj, string key, out object value)
        {
            value = null;
            if (obj == null || string.IsNullOrEmpty(key))
            {
                return false;
            }

            if (obj.TryGetValue(key, out value))
            {
                return true;
            }

            foreach (KeyValuePair<string, object> kvp in obj)
            {
                if (string.Equals(kvp.Key, key, StringComparison.OrdinalIgnoreCase))
                {
                    value = kvp.Value;
                    return true;
                }
            }

            return false;
        }

        public static string GetString(Dictionary<string, object> obj, params string[] keys)
        {
            if (obj == null || keys == null)
            {
                return string.Empty;
            }

            for (int i = 0; i < keys.Length; i++)
            {
                if (TryGetValue(obj, keys[i], out object val) && val != null)
                {
                    string s = val as string ?? Convert.ToString(val, CultureInfo.InvariantCulture);
                    if (!string.IsNullOrWhiteSpace(s))
                    {
                        return s.Trim();
                    }
                }
            }

            return string.Empty;
        }

        public static bool TryGetInt(Dictionary<string, object> obj, out int result, params string[] keys)
        {
            result = 0;
            if (obj == null || keys == null)
            {
                return false;
            }

            for (int i = 0; i < keys.Length; i++)
            {
                if (!TryGetValue(obj, keys[i], out object val) || val == null)
                {
                    continue;
                }

                if (val is long l)
                {
                    result = (int)l;
                    return true;
                }

                if (val is double d)
                {
                    result = (int)Math.Round(d);
                    return true;
                }

                if (val is int iv)
                {
                    result = iv;
                    return true;
                }

                if (val is string s && int.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
                {
                    result = parsed;
                    return true;
                }
            }

            return false;
        }

        public static bool TryGetLong(Dictionary<string, object> obj, out long result, params string[] keys)
        {
            result = 0L;
            if (obj == null || keys == null)
            {
                return false;
            }

            for (int i = 0; i < keys.Length; i++)
            {
                if (!TryGetValue(obj, keys[i], out object val) || val == null)
                {
                    continue;
                }

                if (val is long l)
                {
                    result = l;
                    return true;
                }

                if (val is int iv)
                {
                    result = iv;
                    return true;
                }

                if (val is double d)
                {
                    result = (long)Math.Round(d);
                    return true;
                }

                if (val is string s && long.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed))
                {
                    result = parsed;
                    return true;
                }
            }

            return false;
        }

        public static bool TryGetBool(Dictionary<string, object> obj, out bool result, params string[] keys)
        {
            result = false;
            if (obj == null || keys == null)
            {
                return false;
            }

            for (int i = 0; i < keys.Length; i++)
            {
                if (!TryGetValue(obj, keys[i], out object val) || val == null)
                {
                    continue;
                }

                if (val is bool b)
                {
                    result = b;
                    return true;
                }

                if (val is string s && bool.TryParse(s.Trim(), out bool parsed))
                {
                    result = parsed;
                    return true;
                }
            }

            return false;
        }

        public static Dictionary<string, object> GetObject(Dictionary<string, object> obj, params string[] keys)
        {
            if (obj == null || keys == null)
            {
                return null;
            }

            for (int i = 0; i < keys.Length; i++)
            {
                if (TryGetValue(obj, keys[i], out object val) && val is Dictionary<string, object> dict)
                {
                    return dict;
                }
            }

            return null;
        }

        public static List<object> GetArray(Dictionary<string, object> obj, params string[] keys)
        {
            if (obj == null || keys == null)
            {
                return null;
            }

            for (int i = 0; i < keys.Length; i++)
            {
                if (TryGetValue(obj, keys[i], out object val) && val is List<object> list)
                {
                    return list;
                }
            }

            return null;
        }

        public static string ExtractErrorMessage(Dictionary<string, object> root, string fallback = null)
        {
            if (root != null)
            {
                string direct = GetString(root, "message", "error", "title", "detail");
                if (!string.IsNullOrWhiteSpace(direct))
                {
                    return direct;
                }

                List<object> errors = GetArray(root, "errors");
                if (errors != null && errors.Count > 0)
                {
                    for (int i = 0; i < errors.Count; i++)
                    {
                        if (errors[i] is string errStr && !string.IsNullOrWhiteSpace(errStr))
                        {
                            return errStr.Trim();
                        }
                    }
                }

                Dictionary<string, object> data = GetObject(root, "data");
                if (data != null)
                {
                    string nested = GetString(data, "message", "error");
                    if (!string.IsNullOrWhiteSpace(nested))
                    {
                        return nested;
                    }
                }
            }

            return fallback ?? string.Empty;
        }

        private sealed class Parser
        {
            private readonly string _json;
            private int _pos;

            public Parser(string json)
            {
                _json = json;
                _pos = 0;
            }

            public object ParseValue()
            {
                SkipWhitespace();
                if (_pos >= _json.Length)
                {
                    return null;
                }

                char c = _json[_pos];
                switch (c)
                {
                    case '{':
                        return ParseObject();
                    case '[':
                        return ParseArray();
                    case '"':
                        return ParseString();
                    case 't':
                    case 'f':
                        return ParseBool();
                    case 'n':
                        return ParseNull();
                    default:
                        return ParseNumber();
                }
            }

            private Dictionary<string, object> ParseObject()
            {
                var result = new Dictionary<string, object>(StringComparer.Ordinal);
                _pos++; // '{'

                while (_pos < _json.Length)
                {
                    SkipWhitespace();
                    if (_pos >= _json.Length)
                    {
                        break;
                    }

                    if (_json[_pos] == '}')
                    {
                        _pos++;
                        return result;
                    }

                    if (_json[_pos] != '"')
                    {
                        break;
                    }

                    string key = ParseString();
                    SkipWhitespace();
                    if (_pos >= _json.Length || _json[_pos] != ':')
                    {
                        break;
                    }

                    _pos++; // ':'
                    object value = ParseValue();
                    result[key] = value;

                    SkipWhitespace();
                    if (_pos < _json.Length && _json[_pos] == ',')
                    {
                        _pos++;
                        continue;
                    }

                    if (_pos < _json.Length && _json[_pos] == '}')
                    {
                        _pos++;
                        return result;
                    }
                }

                return result;
            }

            private List<object> ParseArray()
            {
                var list = new List<object>();
                _pos++; // '['

                while (_pos < _json.Length)
                {
                    SkipWhitespace();
                    if (_pos >= _json.Length)
                    {
                        break;
                    }

                    if (_json[_pos] == ']')
                    {
                        _pos++;
                        return list;
                    }

                    list.Add(ParseValue());
                    SkipWhitespace();

                    if (_pos < _json.Length && _json[_pos] == ',')
                    {
                        _pos++;
                        continue;
                    }

                    if (_pos < _json.Length && _json[_pos] == ']')
                    {
                        _pos++;
                        return list;
                    }
                }

                return list;
            }

            private string ParseString()
            {
                var sb = new StringBuilder();
                _pos++; // opening '"'

                while (_pos < _json.Length)
                {
                    char c = _json[_pos++];
                    if (c == '"')
                    {
                        return sb.ToString();
                    }

                    if (c == '\\' && _pos < _json.Length)
                    {
                        char esc = _json[_pos++];
                        switch (esc)
                        {
                            case '"': sb.Append('"'); break;
                            case '\\': sb.Append('\\'); break;
                            case '/': sb.Append('/'); break;
                            case 'b': sb.Append('\b'); break;
                            case 'f': sb.Append('\f'); break;
                            case 'n': sb.Append('\n'); break;
                            case 'r': sb.Append('\r'); break;
                            case 't': sb.Append('\t'); break;
                            case 'u':
                                if (_pos + 4 <= _json.Length)
                                {
                                    string hex = _json.Substring(_pos, 4);
                                    if (int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int codePoint))
                                    {
                                        sb.Append((char)codePoint);
                                    }

                                    _pos += 4;
                                }
                                break;
                            default:
                                sb.Append(esc);
                                break;
                        }
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }

                return sb.ToString();
            }

            private object ParseBool()
            {
                if (_pos + 4 <= _json.Length && string.Compare(_json, _pos, "true", 0, 4, StringComparison.Ordinal) == 0)
                {
                    _pos += 4;
                    return true;
                }

                if (_pos + 5 <= _json.Length && string.Compare(_json, _pos, "false", 0, 5, StringComparison.Ordinal) == 0)
                {
                    _pos += 5;
                    return false;
                }

                _pos++;
                return false;
            }

            private object ParseNull()
            {
                if (_pos + 4 <= _json.Length && string.Compare(_json, _pos, "null", 0, 4, StringComparison.Ordinal) == 0)
                {
                    _pos += 4;
                    return null;
                }

                _pos++;
                return null;
            }

            private object ParseNumber()
            {
                int start = _pos;
                bool isFloat = false;
                while (_pos < _json.Length)
                {
                    char c = _json[_pos];
                    if ((c >= '0' && c <= '9') || c == '-' || c == '+')
                    {
                        _pos++;
                    }
                    else if (c == '.' || c == 'e' || c == 'E')
                    {
                        isFloat = true;
                        _pos++;
                    }
                    else
                    {
                        break;
                    }
                }

                string token = _json.Substring(start, _pos - start);
                if (isFloat)
                {
                    if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
                    {
                        return d;
                    }
                }
                else
                {
                    if (long.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out long l))
                    {
                        return l;
                    }

                    if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
                    {
                        return d;
                    }
                }

                return 0L;
            }

            private void SkipWhitespace()
            {
                while (_pos < _json.Length && char.IsWhiteSpace(_json[_pos]))
                {
                    _pos++;
                }
            }
        }
    }
}

