using System.Collections.Immutable;
using System.Reflection.Metadata;

namespace CrestApps.OrchardCore.Tests.Architecture.OutboundPaths;

/// <summary>
/// Names the types of a compiled signature. Only the names of types of the product matter to the tests, so a primitive
/// keeps its own name and a generic type is the name of its definition.
/// </summary>
/// <param name="name">Names a type of the metadata.</param>
internal sealed class SignatureTypeNames(Func<MetadataReader, EntityHandle, string> name) : ISignatureTypeProvider<string, object>
{
    public string GetArrayType(string elementType, ArrayShape shape)
        => elementType;

    public string GetByReferenceType(string elementType)
        => elementType;

    public string GetFunctionPointerType(MethodSignature<string> signature)
        => nameof(MethodSignature<string>);

    public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments)
        => genericType;

    public string GetGenericMethodParameter(object genericContext, int index)
        => $"!!{index}";

    public string GetGenericTypeParameter(object genericContext, int index)
        => $"!{index}";

    public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired)
        => unmodifiedType;

    public string GetPinnedType(string elementType)
        => elementType;

    public string GetPointerType(string elementType)
        => elementType;

    public string GetPrimitiveType(PrimitiveTypeCode typeCode)
        => typeCode.ToString();

    public string GetSZArrayType(string elementType)
        => elementType;

    public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
        => name(reader, handle);

    public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
        => name(reader, handle);

    public string GetTypeFromSpecification(MetadataReader reader, object genericContext, TypeSpecificationHandle handle, byte rawTypeKind)
        => name(reader, handle);
}
