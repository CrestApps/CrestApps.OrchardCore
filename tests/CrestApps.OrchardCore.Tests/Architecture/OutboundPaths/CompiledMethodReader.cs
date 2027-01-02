using System.IO;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace CrestApps.OrchardCore.Tests.Architecture.OutboundPaths;

/// <summary>
/// Reads the calls and the string literals out of the method bodies of a compiled assembly, without loading it. The
/// compiler moves the body of an async method, a lambda and a local function into generated types and methods; the
/// reader gives them back to the method that was written in the source.
/// </summary>
internal static class CompiledMethodReader
{
    private static readonly SignatureTypeNames _typeNames = new(TypeName);
    private static readonly Dictionary<int, OperandType> _operands = ReadOperandTypes();

    /// <summary>
    /// Reads every method of an assembly that has a body.
    /// </summary>
    /// <param name="assemblyPath">The path of the assembly.</param>
    public static List<CompiledMethod> Read(string assemblyPath)
    {
        using var stream = File.OpenRead(assemblyPath);
        using var peReader = new PEReader(stream);

        if (!peReader.HasMetadata)
        {
            return [];
        }

        var metadata = peReader.GetMetadataReader();
        var assemblyName = metadata.GetString(metadata.GetAssemblyDefinition().Name);
        var methods = new List<CompiledMethod>();

        foreach (var handle in metadata.MethodDefinitions)
        {
            var method = metadata.GetMethodDefinition(handle);

            if (method.RelativeVirtualAddress == 0)
            {
                continue;
            }

            var (typeName, methodName) = SourceNames(metadata, method);
            var calls = new List<CompiledCallSite>();
            var texts = new List<string>();

            ReadBody(
                metadata,
                peReader.GetMethodBody(method.RelativeVirtualAddress).GetILReader(),
                (calledType, calledMethod) => calls.Add(new CompiledCallSite(assemblyName, typeName, methodName, calledType, calledMethod)),
                texts.Add);

            methods.Add(new CompiledMethod(assemblyName, typeName, methodName, calls, texts, [.. method.DecodeSignature(_typeNames, null).ParameterTypes]));
        }

        return methods;
    }

    /// <summary>
    /// Returns the names of the methods an assembly declares, as <c>Type.Method</c>, as they are written in the source.
    /// </summary>
    /// <param name="assemblyPath">The path of the assembly.</param>
    public static HashSet<string> ReadDeclaredMethods(string assemblyPath)
    {
        using var stream = File.OpenRead(assemblyPath);
        using var peReader = new PEReader(stream);
        var metadata = peReader.GetMetadataReader();

        return metadata.MethodDefinitions
            .Select(metadata.GetMethodDefinition)
            .Select(method => SourceNames(metadata, method))
            .Select(names => $"{names.Type}.{names.Method}")
            .ToHashSet(StringComparer.Ordinal);
    }

    private static void ReadBody(MetadataReader metadata, BlobReader body, Action<string, string> onCall, Action<string> onText)
    {
        while (body.RemainingBytes > 0)
        {
            int code = body.ReadByte();

            if (code == 0xFE)
            {
                code = 0xFE00 | body.ReadByte();
            }

            var operand = _operands[code];

            switch (operand)
            {
                case OperandType.InlineMethod:
                case OperandType.InlineTok:
                    if (TryReadMember(metadata, MetadataTokens.EntityHandle(body.ReadInt32()), out var type, out var member))
                    {
                        onCall(type, member);
                    }

                    break;
                case OperandType.InlineString:
                    onText(metadata.GetUserString(MetadataTokens.UserStringHandle(body.ReadInt32() & 0x00FFFFFF)));
                    break;
                case OperandType.InlineSwitch:
                    // Read first: a compound assignment would take the offset from before the read.
                    var targets = body.ReadInt32();
                    body.Offset += targets * 4;
                    break;
                default:
                    body.Offset += SizeOf(operand);
                    break;
            }
        }
    }

    private static bool TryReadMember(MetadataReader metadata, EntityHandle handle, out string type, out string member)
    {
        type = null;
        member = null;

        switch (handle.Kind)
        {
            case HandleKind.MethodSpecification:
                return TryReadMember(metadata, metadata.GetMethodSpecification((MethodSpecificationHandle)handle).Method, out type, out member);
            case HandleKind.MethodDefinition:
                var definition = metadata.GetMethodDefinition((MethodDefinitionHandle)handle);
                type = TypeName(metadata, definition.GetDeclaringType());
                member = metadata.GetString(definition.Name);

                return true;
            case HandleKind.MemberReference:
                var reference = metadata.GetMemberReference((MemberReferenceHandle)handle);

                if (reference.GetKind() != MemberReferenceKind.Method)
                {
                    return false;
                }

                type = TypeName(metadata, reference.Parent);
                member = metadata.GetString(reference.Name);

                return type is not null;
            default:
                return false;
        }
    }

    // The declaring type and the method of a body as they are written in the source: generated nested types are left
    // out, and the source method is the first name between angle brackets, outermost generated type first.
    private static (string Type, string Method) SourceNames(MetadataReader metadata, MethodDefinition method)
    {
        var chain = new List<TypeDefinitionHandle>();

        for (var handle = method.GetDeclaringType(); !handle.IsNil; handle = metadata.GetTypeDefinition(handle).GetDeclaringType())
        {
            chain.Insert(0, handle);
        }

        var source = chain[0];
        var generatedNames = new List<string>();

        foreach (var handle in chain)
        {
            var name = metadata.GetString(metadata.GetTypeDefinition(handle).Name);

            if (name.StartsWith('<'))
            {
                generatedNames.Add(name);
            }
            else
            {
                source = handle;
            }
        }

        generatedNames.Add(metadata.GetString(method.Name));

        var methodName = generatedNames
            .Select(SourceMethodName)
            .FirstOrDefault(name => !string.IsNullOrEmpty(name));

        return (TypeName(metadata, source), methodName ?? metadata.GetString(method.Name));
    }

    private static string SourceMethodName(string generatedName)
    {
        if (!generatedName.StartsWith('<'))
        {
            return generatedName;
        }

        var start = generatedName.LastIndexOf('<', generatedName.IndexOf('>', StringComparison.Ordinal)) + 1;

        return generatedName[start..generatedName.IndexOf('>', StringComparison.Ordinal)];
    }

    private static string TypeName(MetadataReader metadata, EntityHandle handle)
    {
        switch (handle.Kind)
        {
            case HandleKind.TypeDefinition:
                var definition = metadata.GetTypeDefinition((TypeDefinitionHandle)handle);
                var declaring = definition.GetDeclaringType();
                var name = metadata.GetString(definition.Name);

                return declaring.IsNil
                    ? Qualify(metadata.GetString(definition.Namespace), name)
                    : $"{TypeName(metadata, declaring)}+{name}";
            case HandleKind.TypeReference:
                var reference = metadata.GetTypeReference((TypeReferenceHandle)handle);

                return reference.ResolutionScope.Kind == HandleKind.TypeReference
                    ? $"{TypeName(metadata, reference.ResolutionScope)}+{metadata.GetString(reference.Name)}"
                    : Qualify(metadata.GetString(reference.Namespace), metadata.GetString(reference.Name));
            case HandleKind.TypeSpecification:
                return GenericTypeName(metadata, (TypeSpecificationHandle)handle);
            default:
                return null;
        }
    }

    // A member of a generic type names the type in a signature: GENERICINST (0x15), CLASS or VALUETYPE, then the type.
    private static string GenericTypeName(MetadataReader metadata, TypeSpecificationHandle handle)
    {
        var signature = metadata.GetBlobReader(metadata.GetTypeSpecification(handle).Signature);

        if (signature.RemainingBytes < 3 || signature.ReadByte() != 0x15)
        {
            return null;
        }

        signature.ReadByte();

        return TypeName(metadata, signature.ReadTypeHandle());
    }

    private static string Qualify(string typeNamespace, string name)
        => string.IsNullOrEmpty(typeNamespace) ? name : $"{typeNamespace}.{name}";

    private static int SizeOf(OperandType operand)
        => operand switch
        {
            OperandType.InlineNone => 0,
            OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
            OperandType.InlineVar => 2,
            OperandType.InlineI8 or OperandType.InlineR => 8,
            _ => 4,
        };

    private static Dictionary<int, OperandType> ReadOperandTypes()
        => typeof(OpCodes)
            .GetFields()
            .Select(field => field.GetValue(null))
            .OfType<OpCode>()
            .ToDictionary(code => code.Value & 0xFFFF, code => code.OperandType);
}
