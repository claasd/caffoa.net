using System.Runtime.Serialization;

namespace CdIts.Caffoa.Cli.Config;

public class CaffoaConfig
{
    public string? Prefix { get; set; }
    public string? Suffix { get; set; }
    public string? RoutePrefix { get; set; }
    public bool? SplitByTag { get; set; }
    public bool? UseDateOnly { get; set; }
    public bool? UseDateTime { get; set; }
    public bool? WithCancellation { get; set; }
    public bool? ParsePathParameters { get; set; }
    public bool? ParseQueryParameters { get; set; }
    public bool? GenericAdditionalProperties { get; set; }

    public string? GenericAdditionalPropertiesType { get; set; }
    public string? GenericType { get; set; }

    public string GetGenericAdditionalPropertiesType() => GenericAdditionalPropertiesType ?? GetGenericType();

    public string GetGenericType() => GenericType ?? GetBasicGenericType();

    public string GetBasicGenericType() => Flavor switch
    {
        GenerationFlavor.SystemTextJson => "JsonElement?",
        _ => "JToken"
    };

    public List<string>? Imports { get; set; }
    public List<RequestBodyTypeConfig>? RequestBodyType { get; set; }
    public FilterConfig? DurableClient { get; set; }
    public string? FunctionNamePrefix { get; set; }
    public bool? Disposable { get; set; }
    public bool? GenerateResolvedApiFile { get; set; }
    public bool? SimplifyResolvedApiFile { get; set; }
    public bool? Extensions { get; set; }
    public bool? UseInheritance { get; set; }
    public string? AuthorizationLevel { get; set; }
    public bool? AsyncArrays { get; set; }

    public bool? UseConstants { get; set; }
    public bool? PassTags { get; set; }
    public bool? NullableIsDefault { get; set; }
    public bool? NullableIsDefaultForEnums { get; set; }
    
    public bool? DeepCopyDefaultValue { get; set; }
    public bool? RemoveRequiredOnReadonly { get; set; }
    public bool? UseIsolatedWorkerModel { get; set; }
    public bool? GenerateEqualsMethods { get; set; }
    public bool? GenerateCompareOverloads { get; set; }
    public bool? SealClassesWithEqualsMethods { get; set; }

    public bool SealClasses(bool? localEqualsOverride) => !(!SealClassesWithEqualsMethods ?? UseInheritance is true) &&
                                                          (localEqualsOverride ?? GenerateEqualsMethods ?? true);

    public enum EnumCreationMode
    {
        Class,
        Default,
        StaticValues,
        StaticValuesWithoutCheck
    }

    public EnumCreationMode? EnumMode { get; set; }
    public EnumCreationMode GetEnumCreationMode() => EnumMode ?? EnumCreationMode.Default;

    public enum GenerationFlavor
    {
        [EnumMember(Value = "Json.NET")] JsonNet,

        [EnumMember(Value = "System.Text.Json")]
        SystemTextJson,
    }

    public bool? ConstructorOnRequiredObjects { get; set; }
    public GenerationFlavor? Flavor { get; set; }

    public string[]? JsonContentTypes
    {
        get => ConvertibleContentTypes;
        set => ConvertibleContentTypes = value;
    }

    public string[]? ConvertibleContentTypes { get; set; }

    public bool? ParseArrayTypes { get; set; }

    public bool? UseIList { get; set; }

    public bool? InitCollections { get; set; }
    public bool? UseCaching { get; set; }
    public bool? PerFunctionAccessCheck { get; set; }
    public bool? OptionalPayloads { get; set; }

    public CaffoaGlobalConfig MergedWith(CaffoaGlobalConfig general)
    {
        return new CaffoaGlobalConfig()
        {
            Imports = Imports ?? general.Imports,
            Prefix = Prefix ?? general.Prefix,
            Suffix = Suffix ?? general.Suffix,
            RequestBodyType = RequestBodyType ?? general.RequestBodyType,
            RoutePrefix = RoutePrefix ?? general.RoutePrefix,
            UseDateOnly = UseDateOnly ?? general.UseDateOnly,
            UseDateTime = UseDateTime ?? general.UseDateTime,
            Duplicates = general.Duplicates,
            ClearGeneratedFiles = general.ClearGeneratedFiles,
            ParsePathParameters = ParsePathParameters ?? general.ParsePathParameters,
            ParseQueryParameters = ParseQueryParameters ?? general.ParseQueryParameters,
            GenericAdditionalProperties = GenericAdditionalProperties ?? general.GenericAdditionalProperties,
            GenericAdditionalPropertiesType =
                GenericAdditionalPropertiesType ?? general.GenericAdditionalPropertiesType,
            DurableClient = DurableClient ?? general.DurableClient,
            SplitByTag = SplitByTag ?? general.SplitByTag,
            WithCancellation = WithCancellation ?? general.WithCancellation,
            FunctionNamePrefix = FunctionNamePrefix ?? general.FunctionNamePrefix,
            Disposable = Disposable ?? general.Disposable,
            GenerateResolvedApiFile = GenerateResolvedApiFile ?? general.GenerateResolvedApiFile,
            SimplifyResolvedApiFile = SimplifyResolvedApiFile ?? general.SimplifyResolvedApiFile,
            Extensions = Extensions ?? general.Extensions,
            UseInheritance = UseInheritance ?? general.UseInheritance,
            AuthorizationLevel = AuthorizationLevel ?? general.AuthorizationLevel,
            AsyncArrays = AsyncArrays ?? general.AsyncArrays,
            EnumMode = EnumMode ?? general.EnumMode,
            Flavor = Flavor ?? general.Flavor,
            ConstructorOnRequiredObjects = ConstructorOnRequiredObjects ?? general.ConstructorOnRequiredObjects,
            UseConstants = UseConstants ?? general.UseConstants,
            PassTags = PassTags ?? general.PassTags,
            DeepCopyDefaultValue = DeepCopyDefaultValue ?? general.DeepCopyDefaultValue,
            RemoveRequiredOnReadonly = RemoveRequiredOnReadonly ?? general.RemoveRequiredOnReadonly,
            UseIsolatedWorkerModel = UseIsolatedWorkerModel ?? general.UseIsolatedWorkerModel,
            GenerateEqualsMethods = GenerateEqualsMethods ?? general.GenerateEqualsMethods,
            GenerateCompareOverloads = GenerateCompareOverloads ?? general.GenerateCompareOverloads,
            SealClassesWithEqualsMethods = SealClassesWithEqualsMethods ?? general.SealClassesWithEqualsMethods,
            NullableIsDefault = NullableIsDefault ?? general.NullableIsDefault,
            NullableIsDefaultForEnums = NullableIsDefaultForEnums ?? general.NullableIsDefaultForEnums,
            ConvertibleContentTypes = ConvertibleContentTypes ?? general.ConvertibleContentTypes,
            ParseArrayTypes = ParseArrayTypes ?? general.ParseArrayTypes,
            GenericType = GenericType ?? general.GenericType,
            UseIList = UseIList ?? general.UseIList,
            InitCollections = InitCollections ?? general.InitCollections,
            UseCaching = UseCaching ?? general.UseCaching,
            PerFunctionAccessCheck = PerFunctionAccessCheck ?? general.PerFunctionAccessCheck,
            OptionalPayloads = OptionalPayloads ?? general.OptionalPayloads
        };
    }
}