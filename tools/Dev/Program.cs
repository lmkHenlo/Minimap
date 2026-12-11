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
                case "render":
                    return Tests.Render(args.Length > 1 ? args[1] : "render.rgb", args.Length > 2 ? int.Parse(args[2]) : 256);
                default:
                    Console.Error.WriteLine("Unknown task. Use: test | check <Managed dir> | render <out.rgb> [size]");
                    return 2;
            }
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
