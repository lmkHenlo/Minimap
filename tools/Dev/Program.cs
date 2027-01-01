using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;

namespace Minimap.Dev
{
    /// <summary>
    /// Developer checks for Minimap.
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
                case "lava":
                    Tests.LavaTiming();
                    return 0;
                case "fingerprints":
                    return Tests.Fingerprints();
                case "test":
                    return Tests.Run();
                case "check":
                    if (args.Length < 2)
                    {
                        Console.Error.WriteLine("check needs the game's Managed folder.");
                        return 2;
                    }
                    return Check(args[1], args.Length > 2 ? args[2] : Path.Combine("bin", "Release", "Minimap.dll"));
                case "il":
                    return Il(args[1], args[2], args[3], args.Length > 4 ? args[4] : "GameAssembly.dll");
                case "calls":
                    return Calls(args[1], args[2]);
                case "refs":
                    return Refs(args[1], args.Length > 2 ? args[2] : null);
                case "members":
                    return Members(args[1], args[2], args.Length > 3 ? args[3] : "GameAssembly.dll");
                case "render":
                    return Tests.Render(args.Length > 1 ? args[1] : "render.rgb", args.Length > 2 ? int.Parse(args[2]) : 256);
                case "icons":
                    return Tests.RenderIcons(args.Length > 1 ? args[1] : "icons.rgba");
                default:
                    Console.Error.WriteLine("Unknown task. Use: test | check <Managed dir> | render <out.rgb> [size] | icons <out.rgba> | fingerprints");
                    return 2;
            }
        }

        /// <summary>Dev aid: prints the IL of a game method (type full name, method name).</summary>
        private static int Il(string managedDir, string typeName, string methodName, string assembly)
        {
            using AssemblyDefinition game = AssemblyDefinition.ReadAssembly(Path.Combine(managedDir, assembly));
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

        /// <summary>Resolves every game member the plugin's IL refers to; adds the ones the game no longer has.</summary>
        private static int CheckPluginRefs(string managedDir, string pluginDll, List<string> problems)
        {
            var resolver = new DefaultAssemblyResolver();
            resolver.AddSearchDirectory(managedDir);
            resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(pluginDll)));
            using AssemblyDefinition plugin = AssemblyDefinition.ReadAssembly(pluginDll, new ReaderParameters { AssemblyResolver = resolver });
            var seen = new HashSet<string>();
            foreach (TypeDefinition t in plugin.MainModule.GetTypes())
            foreach (MethodDefinition m in t.Methods)
            {
                if (!m.HasBody)
                    continue;
                foreach (Mono.Cecil.Cil.Instruction ins in m.Body.Instructions)
                {
                    if (!(ins.Operand is MemberReference r))
                        continue;
                    TypeReference owner = r as TypeReference ?? r.DeclaringType;
                    string scope = owner?.Scope?.Name ?? "";
                    if (!(scope.StartsWith("GameAssembly") || scope.StartsWith("Mirror") || scope.StartsWith("SharedAssembly")))
                        continue;
                    if (!seen.Add(r.FullName))
                        continue;
                    bool found;
                    try { found = r is TypeReference tr ? tr.Resolve() != null : r is MethodReference mr ? mr.Resolve() != null : r is FieldReference fr && fr.Resolve() != null; }
                    catch (AssemblyResolutionException) { found = false; }
                    if (!found)
                        problems.Add($"{r.FullName} (used by {t.Name}.{m.Name})");
                }
            }
            resolver.Dispose();
            return seen.Count;
        }

        /// <summary>
        /// Audit aid: every member of the game's assemblies (GameAssembly and other non-Unity, non-BCL ones) that the
        /// built plugin calls or reads directly, with the plugin methods that use it and whether GameAccess.Needs
        /// declares it. A directly used member that a game update removes breaks its calling method when it is
        /// compiled, so each one should be declared or kept in a small method of its own.
        /// </summary>
        private static int Refs(string pluginDll, string onlyAssembly)
        {
            using AssemblyDefinition plugin = AssemblyDefinition.ReadAssembly(pluginDll);
            var uses = new SortedDictionary<string, SortedSet<string>>();
            var declared = new HashSet<string>(GameAccess.Needs.Select(n => n.Member == null ? n.Type : n.Type + "." + n.Member));
            foreach (TypeDefinition t in plugin.MainModule.GetTypes())
            foreach (MethodDefinition m in t.Methods)
            {
                if (!m.HasBody)
                    continue;
                foreach (Mono.Cecil.Cil.Instruction ins in m.Body.Instructions)
                {
                    if (!(ins.Operand is MemberReference r) || r.DeclaringType == null)
                        continue;
                    string scope = r.DeclaringType.Scope?.Name ?? "";
                    if (onlyAssembly != null ? !scope.StartsWith(onlyAssembly, StringComparison.OrdinalIgnoreCase)
                                             : !(scope.StartsWith("GameAssembly") || scope.StartsWith("Mirror") || scope.StartsWith("SharedAssembly")))
                        continue;
                    string key = r.DeclaringType.FullName.Replace('/', '.') + "." + (r is MethodReference mr && (mr.Name.StartsWith("get_") || mr.Name.StartsWith("set_")) ? mr.Name.Substring(4) : r.Name);
                    bool write = (r is MethodReference w && w.Name.StartsWith("set_")) || ins.OpCode.Code == Mono.Cecil.Cil.Code.Stfld || ins.OpCode.Code == Mono.Cecil.Cil.Code.Stsfld;
                    if (write)
                        key += " (WRITE)";
                    if (!uses.TryGetValue(key, out SortedSet<string> set))
                        uses[key] = set = new SortedSet<string>();
                    set.Add(t.Name + "." + m.Name);
                }
            }
            bool IsDeclared(string key) => declared.Contains(key.Replace(" (WRITE)", ""));
            foreach (KeyValuePair<string, SortedSet<string>> u in uses)
                Console.WriteLine($"{(IsDeclared(u.Key) ? "declared  " : "DIRECT    ")}{u.Key}  <- {string.Join(", ", u.Value)}");
            Console.WriteLine($"{uses.Count} members, {uses.Keys.Count(k => !IsDeclared(k))} not declared in GameAccess.Needs.");
            return 0;
        }

        /// <summary>
        /// Audit aid: every method in the game's DLL that calls <paramref name="target"/> (Type::Method), with the
        /// integer constant loaded just before the call (e.g. which input mode is passed).
        /// </summary>
        private static int Calls(string managedDir, string target)
        {
            using AssemblyDefinition game = AssemblyDefinition.ReadAssembly(Path.Combine(managedDir, "GameAssembly.dll"));
            foreach (TypeDefinition t in game.MainModule.GetTypes())
            foreach (MethodDefinition m in t.Methods)
            {
                if (!m.HasBody)
                    continue;
                var ins = m.Body.Instructions;
                for (int i = 0; i < ins.Count; i++)
                {
                    if (!(ins[i].Operand is MethodReference r) || (r.DeclaringType.Name + "::" + r.Name) != target)
                        continue;
                    string arg = "?";
                    for (int j = i - 1; j >= 0 && j >= i - 3; j--)
                    {
                        Mono.Cecil.Cil.Instruction a = ins[j];
                        if (a.OpCode.Code == Mono.Cecil.Cil.Code.Ldc_I4 || a.OpCode.Code == Mono.Cecil.Cil.Code.Ldc_I4_S) { arg = Convert.ToString(a.Operand); break; }
                        if (a.OpCode.Name.StartsWith("ldc.i4.")) { arg = a.OpCode.Name.Substring(7); break; }
                    }
                    Console.WriteLine($"{t.FullName}.{m.Name}  arg {arg}");
                }
            }
            return 0;
        }

        /// <summary>
        /// The same checks GameAccess.Init makes at startup, done on the game's DLL on disk; then, when the built
        /// plugin is there, every game member it uses directly (as <c>refs</c> lists them) is resolved against the
        /// game's DLLs too, signature included, so an undeclared member that an update removed is caught as well.
        /// </summary>
        private static int Check(string managedDir, string pluginDll)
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

            int used = File.Exists(pluginDll) ? CheckPluginRefs(managedDir, pluginDll, problems) : -1;
            if (used < 0)
                Console.WriteLine($"No built plugin at {pluginDll}: only the declared members are checked.");
            if (problems.Count == 0)
            {
                Console.WriteLine($"All members found ({GameAccess.Needs.Length} declared{(used >= 0 ? $", {used} used by the plugin" : "")} checked).");
                return 0;
            }
            foreach (string p in problems) Console.WriteLine("MISSING: " + p);
            return 1;
        }
    }
}
