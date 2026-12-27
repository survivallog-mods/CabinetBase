using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SurvivalLog.CabinetShared;

internal static class RailJson
{
    public static object Parse(string s)
    {
        int i = 0;
        var v = JValue(s, ref i);
        JSkipWs(s, ref i);
        if (i != s.Length) throw new FormatException("尾部多余内容 @" + i);
        return v;
    }

    public static string Escape(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new StringBuilder(s.Length + 8);
        foreach (var ch in s)
        {
            switch (ch)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (ch < ' ') sb.Append(' ');
                    else sb.Append(ch);
                    break;
            }
        }
        return sb.ToString();
    }

    private static void JSkipWs(string s, ref int i)
    {
        while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\n' || s[i] == '\r')) i++;
    }

    private static object JValue(string s, ref int i)
    {
        JSkipWs(s, ref i);
        if (i >= s.Length) throw new FormatException("意外结束");
        switch (s[i])
        {
            case '{':
                {
                    i++;
                    var d = new Dictionary<string, object>();
                    JSkipWs(s, ref i);
                    if (i < s.Length && s[i] == '}') { i++; return d; }
                    while (true)
                    {
                        JSkipWs(s, ref i);
                        if (i >= s.Length || s[i] != '"') throw new FormatException("对象键非字符串 @" + i);
                        var k = JString(s, ref i);
                        JSkipWs(s, ref i);
                        if (i >= s.Length || s[i] != ':') throw new FormatException("对象缺冒号 @" + i);
                        i++;
                        d[k] = JValue(s, ref i);
                        JSkipWs(s, ref i);
                        if (i >= s.Length) throw new FormatException("对象意外结束");
                        if (s[i] == ',') { i++; continue; }
                        if (s[i] == '}') { i++; return d; }
                        throw new FormatException("对象缺 ,/} @" + i);
                    }
                }
            case '[':
                {
                    i++;
                    var l = new List<object>();
                    JSkipWs(s, ref i);
                    if (i < s.Length && s[i] == ']') { i++; return l; }
                    while (true)
                    {
                        l.Add(JValue(s, ref i));
                        JSkipWs(s, ref i);
                        if (i >= s.Length) throw new FormatException("数组意外结束");
                        if (s[i] == ',') { i++; continue; }
                        if (s[i] == ']') { i++; return l; }
                        throw new FormatException("数组缺 ,/] @" + i);
                    }
                }
            case '"': return JString(s, ref i);
            case 't':
                if (i + 4 <= s.Length && s.Substring(i, 4) == "true") { i += 4; return true; }
                throw new FormatException("坏字面量 @" + i);
            case 'f':
                if (i + 5 <= s.Length && s.Substring(i, 5) == "false") { i += 5; return false; }
                throw new FormatException("坏字面量 @" + i);
            case 'n':
                if (i + 4 <= s.Length && s.Substring(i, 4) == "null") { i += 4; return null; }
                throw new FormatException("坏字面量 @" + i);
            default:
                return JNumber(s, ref i);
        }
    }

    private static string JString(string s, ref int i)
    {
        i++;
        var sb = new StringBuilder();
        while (true)
        {
            if (i >= s.Length) throw new FormatException("字符串意外结束");
            char c = s[i++];
            if (c == '"') return sb.ToString();
            if (c != '\\') { sb.Append(c); continue; }
            if (i >= s.Length) throw new FormatException("转义意外结束");
            char e = s[i++];
            switch (e)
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
                    if (i + 4 > s.Length) throw new FormatException("\\u 意外结束");
                    sb.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                    i += 4;
                    break;
                default: throw new FormatException("坏转义 \\" + e);
            }
        }
    }

    private static object JNumber(string s, ref int i)
    {
        int start = i;
        if (i < s.Length && (s[i] == '-' || s[i] == '+')) i++;
        bool frac = false;
        while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.' || s[i] == 'e' || s[i] == 'E' || s[i] == '-' || s[i] == '+'))
        {
            if (s[i] == '.' || s[i] == 'e' || s[i] == 'E') frac = true;
            i++;
        }
        if (i == start) throw new FormatException("非法数字 @" + i);
        string tok = s.Substring(start, i - start);
        if (!frac && long.TryParse(tok, NumberStyles.Integer, CultureInfo.InvariantCulture, out var l)) return l;
        return double.Parse(tok, CultureInfo.InvariantCulture);
    }
}
