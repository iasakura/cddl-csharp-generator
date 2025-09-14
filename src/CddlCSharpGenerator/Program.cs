using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace CddlCSharpGenerator;

internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine("Usage: cddl-gen <files.cddl...> -o <outDir> -n <namespace>");
            return 2;
        }

        var files = new List<string>();
        string? outDir = null;
        string ns = "Generated";

        for (int i = 0; i < args.Length; i++)
        {
            var a = args[i];
            if (a == "-o" || a == "--out" )
            {
                outDir = i + 1 < args.Length ? args[++i] : null;
                continue;
            }
            if (a == "-n" || a == "--namespace")
            {
                ns = i + 1 < args.Length ? args[++i] : ns;
                continue;
            }
            files.Add(a);
        }

        if (string.IsNullOrWhiteSpace(outDir))
        {
            Console.Error.WriteLine("Missing -o <outDir>");
            return 2;
        }

        Directory.CreateDirectory(outDir!);

        var allDefs = new Dictionary<string, TypeDef>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            var defs = CddlParser.Parse(text);
            foreach (var d in defs)
            {
                if (allDefs.ContainsKey(d.Name))
                {
                    Console.Error.WriteLine($"Duplicate type name: {d.Name}");
                    return 1;
                }
                allDefs[d.Name] = d;
            }
        }

        var gen = new CodeGen(ns, allDefs);
        foreach (var def in allDefs.Values)
        {
            var code = gen.Generate(def);
            var fileName = Path.Combine(outDir!, ToPascal(def.Name) + ".g.cs");
            File.WriteAllText(fileName, code, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            Console.WriteLine($"[CDDL] Generated {Path.GetFileName(fileName)}");
        }

        return 0;

        static string ToPascal(string name)
            => CodeGen.ToPascal(name);
    }
}

internal static class CddlParser
{
    public static IReadOnlyList<TypeDef> Parse(string text)
    {
        text = StripComments(text);
        var i = 0;
        var defs = new List<TypeDef>();
        while (SkipWs(text, ref i))
        {
            var name = ParseIdent(text, ref i) ?? throw Err("type name expected", text, i);
            SkipWs(text, ref i);
            Expect(text, ref i, '=');
            SkipWs(text, ref i);
            Expect(text, ref i, '{');
            var fields = new List<FieldDef>();
            SkipWs(text, ref i);
            while (i < text.Length && text[i] != '}')
            {
                bool optional = false;
                if (text[i] == '?')
                {
                    optional = true;
                    i++;
                    SkipWs(text, ref i);
                }
                var key = ParseIdent(text, ref i) ?? throw Err("field name expected", text, i);
                SkipWs(text, ref i);
                Expect(text, ref i, ':');
                SkipWs(text, ref i);
                var typeTok = ParseTypeToken(text, ref i) ?? throw Err("type token expected", text, i);
                fields.Add(new FieldDef(key, typeTok, optional));
                SkipWs(text, ref i);
                if (i < text.Length && text[i] == ',')
                {
                    i++;
                    SkipWs(text, ref i);
                }
            }
            Expect(text, ref i, '}');
            defs.Add(new TypeDef(name, fields));
            SkipWs(text, ref i);
        }
        return defs;
    }

    private static string StripComments(string s)
    {
        var sb = new StringBuilder(s.Length);
        using var sr = new StringReader(s);
        string? line;
        while ((line = sr.ReadLine()) != null)
        {
            var idx = line.IndexOf(';');
            if (idx >= 0) line = line.Substring(0, idx);
            sb.AppendLine(line);
        }
        return sb.ToString();
    }

    private static Exception Err(string message, string text, int pos)
        => new FormatException(message + " at position " + pos.ToString(CultureInfo.InvariantCulture));

    private static bool SkipWs(string text, ref int i)
    {
        while (i < text.Length && char.IsWhiteSpace(text, i)) i++;
        return i < text.Length;
    }

    private static void Expect(string text, ref int i, char ch)
    {
        if (i >= text.Length || text[i] != ch)
            throw new FormatException($"Expected '{ch}' at position {i}");
        i++;
    }

    private static string? ParseIdent(string text, ref int i)
    {
        if (i >= text.Length) return null;
        int start = i;
        if (!(char.IsLetter(text, i) || text[i] == '_' )) return null;
        i++;
        while (i < text.Length)
        {
            var c = text[i];
            if (char.IsLetterOrDigit(c) || c == '_' || c == '-') i++;
            else break;
        }
        return text.Substring(start, i - start);
    }

    private static string? ParseTypeToken(string text, ref int i)
    {
        // accept basic tokens or identifiers
        return ParseIdent(text, ref i);
    }
}

internal sealed record TypeDef(string Name, IReadOnlyList<FieldDef> Fields);
internal sealed record FieldDef(string Name, string TypeToken, bool Optional);

internal sealed class CodeGen
{
    private readonly string _ns;
    private readonly Dictionary<string, TypeDef> _defs;

    public CodeGen(string ns, Dictionary<string, TypeDef> defs)
    {
        _ns = ns;
        _defs = defs;
    }

    public string Generate(TypeDef def)
    {
        var sb = new StringBuilder();
        sb.AppendLine("// <auto-generated/>");
        sb.AppendLine("using System;");
        sb.AppendLine("using System.Collections.Generic;");
        sb.AppendLine("using System.Formats.Cbor;");
        sb.AppendLine();
        sb.AppendLine($"namespace {_ns}");
        sb.AppendLine("{");
        var className = ToPascal(def.Name);
        sb.AppendLine($"public sealed class {className}");
        sb.AppendLine("{");

        // Properties
        foreach (var f in def.Fields)
        {
            var csType = MapType(f.TypeToken, f.Optional);
            var propName = ToPascal(f.Name);
            sb.AppendLine($"    public {csType} {propName} {{ get; set; }}");
        }
        if (def.Fields.Count > 0) sb.AppendLine();

        // FromCbor overloads
        sb.AppendLine($"    public static {className} FromCbor(byte[] data)");
        sb.AppendLine("    {");
        sb.AppendLine("        if (data == null) throw new ArgumentNullException(nameof(data));");
        sb.AppendLine("        var reader = new CborReader(new ReadOnlyMemory<byte>(data), CborConformanceMode.Strict);");
        sb.AppendLine("        return ReadFromCbor(reader);");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine($"    public static {className} FromCbor(ReadOnlyMemory<byte> data)");
        sb.AppendLine("    {");
        sb.AppendLine("        var reader = new CborReader(data, CborConformanceMode.Strict);");
        sb.AppendLine("        return ReadFromCbor(reader);");
        sb.AppendLine("    }");
        sb.AppendLine();

        // ToCbor
        sb.AppendLine("    public byte[] ToCbor()");
        sb.AppendLine("    {");
        sb.AppendLine("        var writer = new CborWriter();");
        sb.AppendLine("        WriteToCbor(writer);");
        sb.AppendLine("        return writer.Encode();");
        sb.AppendLine("    }");
        sb.AppendLine();

        // internal read/write
        sb.AppendLine($"    internal static {className} ReadFromCbor(CborReader reader)");
        sb.AppendLine("    {");
        sb.AppendLine($"        var result = new {className}();");
        foreach (var f in def.Fields)
        {
            sb.AppendLine($"        bool seen_{ToCamel(f.Name)} = false;");
        }
        sb.AppendLine("        var state = reader.PeekState();");
        sb.AppendLine("        if (state != CborReaderState.StartMap) throw new FormatException(\"CBOR map expected\");");
        sb.AppendLine("        reader.ReadStartMap();");
        sb.AppendLine("        while (reader.PeekState() != CborReaderState.EndMap)");
        sb.AppendLine("        {");
        sb.AppendLine("            var key = reader.ReadTextString();");
        sb.AppendLine("            switch (key)");
        sb.AppendLine("            {");
        foreach (var f in def.Fields)
        {
            var propName = ToPascal(f.Name);
            var csType = MapType(f.TypeToken, f.Optional);
            sb.AppendLine($"                case \"{f.Name}\":");
            sb.AppendLine("                {");
            sb.AppendLine($"                    {ReadValueInto("result", propName, f.TypeToken, f.Optional)}");
            sb.AppendLine($"                    seen_{ToCamel(f.Name)} = true;");
            sb.AppendLine("                    break;");
            sb.AppendLine("                }");
        }
        sb.AppendLine("                default:");
        sb.AppendLine("                    reader.SkipValue();");
        sb.AppendLine("                    break;");
        sb.AppendLine("            }");
        sb.AppendLine("        }");
        sb.AppendLine("        reader.ReadEndMap();");
        foreach (var f in def.Fields.Where(f => !f.Optional))
        {
            var propName = ToPascal(f.Name);
            sb.AppendLine($"        if (!seen_{ToCamel(f.Name)}) throw new FormatException(\"Required field '{f.Name}' missing\");");
        }
        sb.AppendLine("        return result;");
        sb.AppendLine("    }");
        sb.AppendLine();

        sb.AppendLine("    internal void WriteToCbor(CborWriter writer)");
        sb.AppendLine("    {");
        // compute map size
        sb.AppendLine("        int mapSize = 0;");
        foreach (var f in def.Fields)
        {
            var prop = ToPascal(f.Name);
            if (IsReferenceType(f.TypeToken))
            {
                if (f.Optional)
                {
                    sb.AppendLine($"        if (this.{prop} != null) mapSize++;");
                }
                else
                {
                    sb.AppendLine($"        mapSize++;");
                }
            }
            else
            {
                if (f.Optional)
                    sb.AppendLine($"        if (this.{prop}.HasValue) mapSize++;");
                else
                    sb.AppendLine($"        mapSize++;");
            }
        }
        sb.AppendLine("        writer.WriteStartMap(mapSize);");
        foreach (var f in def.Fields)
        {
            var prop = ToPascal(f.Name);
            if (IsReferenceType(f.TypeToken))
            {
                if (f.Optional)
                {
                    sb.AppendLine($"        if (this.{prop} != null) {{ writer.WriteTextString(\"{f.Name}\"); {WriteValue($"this.{prop}", f.TypeToken)} }}");
                }
                else
                {
                    sb.AppendLine($"        writer.WriteTextString(\"{f.Name}\"); {WriteValue($"this.{prop}", f.TypeToken)}");
                }
            }
            else
            {
                if (f.Optional)
                {
                    sb.AppendLine($"        if (this.{prop}.HasValue) {{ writer.WriteTextString(\"{f.Name}\"); {WriteValue($"this.{prop}.Value", f.TypeToken)} }}");
                }
                else
                {
                    sb.AppendLine($"        writer.WriteTextString(\"{f.Name}\"); {WriteValue($"this.{prop}", f.TypeToken)}");
                }
            }
        }
        sb.AppendLine("        writer.WriteEndMap();");
        sb.AppendLine("    }");

        sb.AppendLine("}");
        sb.AppendLine("}");
        return sb.ToString();
    }

    public static string ToPascal(string name)
    {
        var parts = name.Replace('-', '_').Split(new[]{'_'}, StringSplitOptions.RemoveEmptyEntries);
        var sb = new StringBuilder();
        foreach (var p in parts)
        {
            if (p.Length == 0) continue;
            sb.Append(char.ToUpperInvariant(p[0]));
            if (p.Length > 1) sb.Append(p.Substring(1));
        }
        return sb.ToString();
    }

    private static string ToCamel(string name)
    {
        var p = ToPascal(name);
        return p.Length == 0 ? p : char.ToLowerInvariant(p[0]) + p.Substring(1);
    }

    private static string MapType(string typeToken, bool optional)
    {
        string t;
        switch (typeToken)
        {
            case "tstr": t = "string"; break;
            case "bstr": t = "byte[]"; break;
            case "bool": t = "bool"; break;
            case "int": t = "long"; break;
            case "uint": t = "ulong"; break;
            case "float": t = "double"; break;
            default:
                // user type reference
                t = ToPascal(typeToken);
                break;
        }
        if (optional && (t == "bool" || t == "long" || t == "ulong" || t == "double"))
            return t + "?";
        return t;
    }

    private static bool IsReferenceType(string typeToken)
    {
        switch (typeToken)
        {
            case "tstr":
            case "bstr":
                return true;
            default:
                // user types are reference types (classes)
                if (!IsPrimitive(typeToken)) return true;
                return false;
        }
    }

    private static bool IsPrimitive(string typeToken)
        => typeToken == "tstr" || typeToken == "bstr" || typeToken == "bool" || typeToken == "int" || typeToken == "uint" || typeToken == "float";

    private static string ReadValueInto(string targetVar, string propName, string typeToken, bool optional)
    {
        switch (typeToken)
        {
            case "tstr": return targetVar + "." + propName + " = reader.ReadTextString();";
            case "bstr": return targetVar + "." + propName + " = reader.ReadByteString();";
            case "bool": return targetVar + "." + propName + " = reader.ReadBoolean();";
            case "float": return targetVar + "." + propName + " = reader.ReadDouble();";
            case "int":
                return "{ var st = reader.PeekState(); if (st == CborReaderState.UnsignedInteger) { var u = reader.ReadUInt64(); if (u > long.MaxValue) throw new FormatException(\"int overflow\"); " + targetVar + "." + propName + " = (long)u; } else if (st == CborReaderState.NegativeInteger) { " + targetVar + "." + propName + " = reader.ReadInt64(); } else throw new FormatException(\"integer expected\"); }";
            case "uint":
                return "{ if (reader.PeekState() != CborReaderState.UnsignedInteger) throw new FormatException(\"unsigned integer expected\"); " + targetVar + "." + propName + " = reader.ReadUInt64(); }";
            default:
                // user type
                var typeName = ToPascal(typeToken);
                return targetVar + "." + propName + " = " + typeName + ".ReadFromCbor(reader);";
        }
    }

    private static string WriteValue(string expr, string typeToken)
    {
        switch (typeToken)
        {
            case "tstr": return "writer.WriteTextString(" + expr + ");";
            case "bstr": return "writer.WriteByteString(" + expr + ");";
            case "bool": return "writer.WriteBoolean(" + expr + ");";
            case "float": return "writer.WriteDouble(" + expr + ");";
            case "int": return "writer.WriteInt64(" + expr + ");";
            case "uint": return "writer.WriteUInt64(" + expr + ");";
            default:
                var typeName = ToPascal(typeToken);
                return expr + ".WriteToCbor(writer);";
        }
    }
}
