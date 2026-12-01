using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Sinuca.Core.Rede
{
    /// <summary>
    /// JSON mínimo e sem dependências (o núcleo não usa a Unity): objeto = Dictionary&lt;string, object&gt;,
    /// lista = List&lt;object&gt;, número = double, texto = string, bool e null.
    /// Números saem com "R" (ida e volta exata do double): a mesa que um aparelho manda chega bit a bit igual no outro.
    /// </summary>
    public static class Json
    {
        // ------------------------------------------------------------------ leitura
        public static object Ler(string s)
        {
            if (s == null) throw new FormatException("json nulo");
            int i = 0;
            var v = Valor(s, ref i);
            Espacos(s, ref i);
            if (i != s.Length) throw new FormatException($"sobrou texto na posição {i}");
            return v;
        }

        public static bool TentarLer(string s, out object v)
        {
            try { v = Ler(s); return true; }
            catch (FormatException) { v = null; return false; }
        }

        static void Espacos(string s, ref int i)
        {
            while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\n' || s[i] == '\r')) i++;
        }

        static object Valor(string s, ref int i)
        {
            Espacos(s, ref i);
            if (i >= s.Length) throw new FormatException("json acabou no meio");
            char c = s[i];
            switch (c)
            {
                case '{': return Objeto(s, ref i);
                case '[': return Lista(s, ref i);
                case '"': return Texto(s, ref i);
                case 't': Palavra(s, ref i, "true"); return true;
                case 'f': Palavra(s, ref i, "false"); return false;
                case 'n': Palavra(s, ref i, "null"); return null;
                default:
                    if (c == '-' || (c >= '0' && c <= '9')) return Numero(s, ref i);
                    throw new FormatException($"caractere inesperado '{c}' na posição {i}");
            }
        }

        static void Palavra(string s, ref int i, string p)
        {
            if (string.CompareOrdinal(s, i, p, 0, p.Length) != 0) throw new FormatException($"esperava {p} na posição {i}");
            i += p.Length;
        }

        static Dictionary<string, object> Objeto(string s, ref int i)
        {
            var d = new Dictionary<string, object>();
            i++; // {
            Espacos(s, ref i);
            if (i < s.Length && s[i] == '}') { i++; return d; }
            while (true)
            {
                Espacos(s, ref i);
                if (i >= s.Length || s[i] != '"') throw new FormatException($"esperava chave na posição {i}");
                var k = Texto(s, ref i);
                Espacos(s, ref i);
                if (i >= s.Length || s[i] != ':') throw new FormatException($"esperava ':' na posição {i}");
                i++;
                d[k] = Valor(s, ref i);
                Espacos(s, ref i);
                if (i >= s.Length) throw new FormatException("objeto sem fim");
                if (s[i] == ',') { i++; continue; }
                if (s[i] == '}') { i++; return d; }
                throw new FormatException($"esperava ',' ou '}}' na posição {i}");
            }
        }

        static List<object> Lista(string s, ref int i)
        {
            var l = new List<object>();
            i++; // [
            Espacos(s, ref i);
            if (i < s.Length && s[i] == ']') { i++; return l; }
            while (true)
            {
                l.Add(Valor(s, ref i));
                Espacos(s, ref i);
                if (i >= s.Length) throw new FormatException("lista sem fim");
                if (s[i] == ',') { i++; continue; }
                if (s[i] == ']') { i++; return l; }
                throw new FormatException($"esperava ',' ou ']' na posição {i}");
            }
        }

        static string Texto(string s, ref int i)
        {
            i++; // "
            var sb = new StringBuilder();
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                if (i >= s.Length) break;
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
                        if (i + 4 > s.Length) throw new FormatException("\\u incompleto");
                        sb.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        i += 4;
                        break;
                    default: throw new FormatException($"escape inválido \\{e}");
                }
            }
            throw new FormatException("texto sem fim");
        }

        static double Numero(string s, ref int i)
        {
            int ini = i;
            if (s[i] == '-') i++;
            while (i < s.Length && ((s[i] >= '0' && s[i] <= '9') || s[i] == '.' || s[i] == 'e' || s[i] == 'E' || s[i] == '+' || s[i] == '-')) i++;
            if (!double.TryParse(s.Substring(ini, i - ini), NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
                throw new FormatException($"número inválido na posição {ini}");
            return v;
        }

        // ------------------------------------------------------------------ escrita
        public static string Escrever(object v)
        {
            var sb = new StringBuilder();
            Escrever(sb, v);
            return sb.ToString();
        }

        static void Escrever(StringBuilder sb, object v)
        {
            switch (v)
            {
                case null: sb.Append("null"); break;
                case string t: Aspas(sb, t); break;
                case bool b: sb.Append(b ? "true" : "false"); break;
                case double d: Num(sb, d); break;
                case float f: Num(sb, f); break;
                case int n: sb.Append(n.ToString(CultureInfo.InvariantCulture)); break;
                case long n: sb.Append(n.ToString(CultureInfo.InvariantCulture)); break;
                case JsonCru cru: sb.Append(cru.Texto); break;
                case IDictionary<string, object> d:
                {
                    sb.Append('{');
                    bool primeiro = true;
                    foreach (var kv in d)
                    {
                        if (!primeiro) sb.Append(',');
                        primeiro = false;
                        Aspas(sb, kv.Key);
                        sb.Append(':');
                        Escrever(sb, kv.Value);
                    }
                    sb.Append('}');
                    break;
                }
                case System.Collections.IEnumerable l:
                {
                    sb.Append('[');
                    bool primeiro = true;
                    foreach (var x in l)
                    {
                        if (!primeiro) sb.Append(',');
                        primeiro = false;
                        Escrever(sb, x);
                    }
                    sb.Append(']');
                    break;
                }
                default: throw new ArgumentException($"tipo sem JSON: {v.GetType().Name}");
            }
        }

        static void Num(StringBuilder sb, double d)
        {
            if (double.IsNaN(d) || double.IsInfinity(d)) { sb.Append("null"); return; }
            sb.Append(d.ToString("R", CultureInfo.InvariantCulture));
        }

        static void Aspas(StringBuilder sb, string t)
        {
            sb.Append('"');
            foreach (char c in t)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20 || c == '\u2028' || c == '\u2029') sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        // ------------------------------------------------------------------ acesso
        public static Dictionary<string, object> Obj(object v) => v as Dictionary<string, object>;
        public static List<object> Lst(object v) => v as List<object> ?? new List<object>();

        public static object Pegar(this Dictionary<string, object> d, string k) => d != null && d.TryGetValue(k, out var v) ? v : null;
        public static Dictionary<string, object> PegarObj(this Dictionary<string, object> d, string k) => Pegar(d, k) as Dictionary<string, object>;
        public static List<object> PegarLst(this Dictionary<string, object> d, string k) => Lst(Pegar(d, k));
        public static string PegarTxt(this Dictionary<string, object> d, string k, string padrao = "") => Pegar(d, k) is string s ? s : padrao;
        public static double PegarNum(this Dictionary<string, object> d, string k, double padrao = 0) => Pegar(d, k) is double x ? x : padrao;
        public static int PegarInt(this Dictionary<string, object> d, string k, int padrao = 0) => Pegar(d, k) is double x ? (int)Math.Round(x) : padrao;
        public static int? PegarIntOuNulo(this Dictionary<string, object> d, string k) => Pegar(d, k) is double x ? (int)Math.Round(x) : (int?)null;
        public static bool PegarBool(this Dictionary<string, object> d, string k, bool padrao = false) => Pegar(d, k) is bool b ? b : padrao;
    }

    /// <summary>Trecho já em JSON, escrito como está.</summary>
    public sealed class JsonCru
    {
        public readonly string Texto;
        public JsonCru(string texto) { Texto = texto; }
    }
}
