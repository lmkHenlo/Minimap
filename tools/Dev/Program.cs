using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;

namespace HenlosMinimap.Dev
{
    /// <summary>
    /// Developer checks for Henlo's Minimap.
    ///   test                 run the unit tests (no game needed)
    ///   check &lt;Managed dir&gt;  confirm the game still has every member the plugin depends on
    /// </summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            string task = args.Length > 0 ? args[0].ToLowerInvariant() : "test";
            switch (task)
            {
                case "test":
                    return Tests.Run();
                case "check":
                    if (args.Length < 2)
                    {
                        Console.Error.WriteLine("check needs the game's Managed folder.");
                        return 2;
                    }
                    return Check(args[1]);
                case "il":
                    return Il(args[1], args[2], args[3]);
                case "members":
                    return Members(args[1], args[2], args.Length > 3 ? args[3] : "GameAssembly.dll");
                case "render":
                    return Tests.Render(args.Length > 1 ? args[1] : "render.rgb", args.Length > 2 ? int.Parse(args[2]) : 256);
                case "icons":
                    return Tests.RenderIcons(args.Length > 1 ? args[1] : "icons.rgba");
                default:
                    Console.Error.WriteLine("Unknown task. Use: test | check <Managed dir> | render <out.rgb> [size] | icons <out.rgba>");
                    return 2;
            }
        }

        /// <summary>Dev aid: prints the IL of a game method (type full name, method name).</summary>
        private static int Il(string managedDir, string typeName, string methodName)
        {
            using AssemblyDefinition game = AssemblyDefinition.ReadAssembly(Path.Combine(managedDir, "GameAssembly.dll"));
            foreach (TypeDefinition t in game.MainModule.GetTypes())
                if (t.FullName == typeName)
                    foreach (MethodDefinition m in t.Methods)
                        if (m.Name == methodName && m.HasBody)
                        {
                            Console.WriteLine($"{m.FullName}");
                            foreach (Mono.Cecil.Cil.Instruction i in m.Body.Instructions)
                                Console.WriteLine($"  {i}");
                        }
            return 0;
        }

        /// <summary>Dev aid: lists the members of types (in the game's DLL, or <paramref name="assembly"/>) whose name matches <paramref name="pattern"/>.</summary>
        private static int Members(string managedDir, string pattern, string assembly)
        {
            using AssemblyDefinition game = AssemblyDefinition.ReadAssembly(Path.Combine(managedDir, assembly));
            foreach (TypeDefinition t in game.MainModule.GetTypes())
            {
                if (!System.Text.RegularExpressions.Regex.IsMatch(t.FullName, pattern))
                    continue;
                Console.WriteLine($"{t.FullName} : {t.BaseType?.FullName}");
                foreach (FieldDefinition f in t.Fields)
                    Console.WriteLine($"  field {(f.IsStatic ? "static " : "")}{(f.IsPublic ? "public " : "")}{f.FieldType.Name} {f.Name}");
                foreach (PropertyDefinition p in t.Properties)
                    Console.WriteLine($"  prop {((p.GetMethod?.IsPublic ?? false) ? "public " : "")}{((p.GetMethod?.IsStatic ?? false) ? "static " : "")}{p.PropertyType.Name} {p.Name}");
                foreach (MethodDefinition m in t.Methods)
                    if (!m.IsGetter && !m.IsSetter)
                        Console.WriteLine($"  method {(m.IsPublic ? "public " : "")}{(m.IsStatic ? "static " : "")}{m.Name}({m.Parameters.Count})");
            }
            return 0;
        }

        /// <summary>The same checks GameAccess.Init makes at startup, done on the game's DLL on disk.</summary>
        private static int Check(string managedDir)
        {
            string path = Path.Combine(managedDir, "GameAssembly.dll");
            using AssemblyDefinition game = AssemblyDefinition.ReadAssembly(path);
            var problems = new List<string>();

            foreach (GameAccess.Need need in GameAccess.Needs)
            {
                TypeDefinition type = game.MainModule.GetType(need.Type);
                if (type == null)
                {
                    problems.Add($"{need.Type} (type)");
                    continue;
                }
                switch (need.Kind)
                {
                    case GameAccess.Kind.Type:
                        break;
                    case GameAccess.Kind.Method:
                        if (!type.Methods.Any(m => m.Name == need.Member)) problems.Add($"{need} (method)");
                        break;
                    case GameAccess.Kind.Property:
                        if (!type.Properties.Any(p => p.Name == need.Member)) problems.Add($"{need} (property)");
                        break;
                    case GameAccess.Kind.MethodPrefix:
                        if (!type.Methods.Any(m => m.Name.StartsWith(need.Member, StringComparison.Ordinal))) problems.Add($"{need}* (method)");
                        break;
                    default:
                        FieldDefinition field = type.Fields.FirstOrDefault(f => f.Name == need.Member);
                        if (field == null) problems.Add($"{need} (field)");
                        else if (field.IsStatic != (need.Kind == GameAccess.Kind.StaticField)) problems.Add($"{need} (static-ness changed)");
                        else if (need.FieldType != null && field.FieldType.FullName != need.FieldType)
                            problems.Add($"{need}: type is {field.FieldType.FullName}, expected {need.FieldType}");
                        break;
                }
            }

            if (problems.Count == 0)
            {
                Console.WriteLine($"All members found ({GameAccess.Needs.Length} checked).");
                return 0;
            }
            foreach (string p in problems) Console.WriteLine("MISSING: " + p);
            return 1;
        }
    }
}
