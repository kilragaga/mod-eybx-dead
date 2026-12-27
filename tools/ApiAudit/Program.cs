using Mono.Cecil;
var resolver = new DefaultAssemblyResolver();
resolver.AddSearchDirectory(args[1]);
resolver.AddSearchDirectory(Path.GetFullPath(Path.Combine(args[1], "..", "net6")));
using var module = ModuleDefinition.ReadModule(args[0], new ReaderParameters { AssemblyResolver = resolver });
var failures = new SortedSet<string>();
var checkedCalls = new HashSet<string>();
var unresolved = new SortedSet<string>();
foreach (var type in module.GetTypes())
foreach (var method in type.Methods.Where(m => m.HasBody))
foreach (var ins in method.Body.Instructions)
{
    if (ins.Operand is not MethodReference reference || !(reference.DeclaringType.Namespace.StartsWith("UnityEngine")
        || reference.DeclaringType.Namespace.StartsWith("Il2Cpp") && !reference.DeclaringType.Namespace.StartsWith("Il2CppInterop"))) continue;
    try
    {
        var target = reference.Resolve();
        if (target == null) { unresolved.Add(reference.FullName); continue; }
        checkedCalls.Add(target.FullName);
        // Generated IL2CPP boxed value types appear as managed classes. A native
        // Frame generic copy into ref T would overwrite its reference temporary.
        if (reference is GenericInstanceMethod generic
            && (reference.DeclaringType.Name is "FrameBase" or "FrameThreadSafe")
            && (reference.Name is "Get" or "TryGet" or "Set" or "GetComponentIterator"))
            foreach (var argument in generic.GenericArguments)
            {
                var typeArgument = argument.Resolve();
                if (typeArgument != null && !typeArgument.IsValueType)
                    failures.Add(method.FullName + " -> unsafe Frame generic with managed reference type: " + reference.FullName);
                else if (typeArgument != null && HasTruncatedBuffer(typeArgument, new()))
                    failures.Add(method.FullName + " -> unsafe Frame generic with truncated inline buffer: " + reference.FullName);
            }
        if (target.HasBody && target.Body.Instructions.Any(i => i.Operand is string s && s.Contains("Method unstripping failed")))
            failures.Add(method.FullName + " -> " + target.FullName);
        if (target.HasBody && target.Body.Instructions.Any(i => i.OpCode.Name == "newobj" && i.Operand is MethodReference ctor && ctor.DeclaringType.IsPointer))
            failures.Add(method.FullName + " -> invalid pointer constructor in " + target.FullName);
    }
    catch (Exception ex) { unresolved.Add(reference.FullName + " : " + ex.GetType().Name); }
}
Console.WriteLine($"Direct Unity/IL2CPP API targets checked: {checkedCalls.Count}; known invalid stubs/constructors/unsafe generic copies: {failures.Count}; unresolved: {unresolved.Count}");
foreach (var line in failures) Console.WriteLine("STRIPPED: " + line);
foreach (var line in unresolved) Console.WriteLine("UNRESOLVED: " + line);
Environment.ExitCode = failures.Count == 0 && unresolved.Count == 0 ? 0 : 1;

static bool HasTruncatedBuffer(TypeDefinition type, HashSet<string> visited)
{
    if (!visited.Add(type.FullName) || !type.IsValueType || type.IsPrimitive || type.IsEnum) return false;
    if (type.Name.Contains("FixedBuffer", StringComparison.Ordinal) && type.ClassSize <= 1) return true;
    foreach (var field in type.Fields.Where(f => !f.IsStatic && !f.FieldType.IsPointer))
    {
        var nested = field.FieldType.Resolve();
        if (nested != null && HasTruncatedBuffer(nested, visited)) return true;
    }
    return false;
}
