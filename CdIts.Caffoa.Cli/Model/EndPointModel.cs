using CdIts.Caffoa.Cli.Config;

namespace CdIts.Caffoa.Cli.Model;

public class EndPointModel
{
    public string Operation { get; }
    public string Name { get; }
    public string Route { get; }
    public string Tag => Tags.FirstOrDefault() ?? "default";
    public string[] Tags { get; }
    public List<ParameterObject> Parameters { get; set; } = new();

    public List<string> DocumentationLines { get; set; } = new();
    public List<ResponseModel> Responses { get; set; } = new();
    public bool HasRequestBody { get; set; }
    public IBodyModel RequestBodyType { get; set; } = new NullBodyModel();
    public List<string> Imports { get; } = new();
    public bool DurableClient { get; set; }
    public bool Deprecated { get; set; }
    public bool DeprecatedAsError { get; set; }
    public string? Description { get; set; }
    public string? Alias { get; set; }
    public bool RequestBodyIsRequired { get; set; }

    /// <summary>
    /// true, if the request body is not required and optional payloads are enabled.
    /// Selection (oneOf) bodies are never optional, as the matching overload cannot be determined without a body.
    /// </summary>
    public bool HasOptionalRequestBody(CaffoaConfig config) =>
        config.OptionalPayloads is true && HasRequestBody && !RequestBodyIsRequired &&
        RequestBodyType is not SelectionBodyModel;

    public EndPointModel(string operation, string name, string route, string[] tags)
    {
        Operation = operation.ToLower();
        Name = name;
        Route = route;
        Tags = tags;
    }
}
