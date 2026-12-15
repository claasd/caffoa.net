using System.Text;
using CdIts.Caffoa.Cli.Config;
using CdIts.Caffoa.Cli.Generator.Formatter;
using CdIts.Caffoa.Cli.Model;

namespace CdIts.Caffoa.Cli.Generator;

public class FunctionsGenerator
{
    private readonly FunctionConfig _functionConfig;
    private readonly CaffoaConfig _config;
    private readonly string? _modelNamespace;

    public FunctionsGenerator(FunctionConfig service, CaffoaConfig mergedConfig, string? modelNamespace)
    {
        _functionConfig = service;
        _config = mergedConfig;
        _modelNamespace = modelNamespace;
    }

    public void GenerateFunctions(List<EndPointModel> endpoints)
    {
        if (_config.SplitByTag is true)
        {
            var tags = endpoints.Select(e => e.Tag).Distinct();
            foreach (var tag in tags)
            {
                GenerateFunctions(endpoints.Where(e => e.Tag == tag).ToList(), tag.ToObjectName());
            }
        }
        else
        {
            GenerateFunctions(endpoints, "");
        }
    }

    public void GenerateFunctions(List<EndPointModel> endpoints, string namePrefix)
    {
        var imports = new List<string>();
        if (_config.UseIsolatedWorkerModel is false)
        {
            imports.Add("Microsoft.Azure.WebJobs");
            imports.Add("Microsoft.Azure.WebJobs.Extensions.Http");
            if (endpoints.Find(e => e.DurableClient) != null)
                imports.Add("Microsoft.Azure.WebJobs.Extensions.DurableTask");
        }
        else
        {
            imports.Add("Microsoft.Azure.Functions.Worker");
            if (endpoints.Find(e => e.DurableClient) != null)
                imports.Add("Microsoft.DurableTask.Client");
        }

        endpoints.ForEach(e => imports.AddRange(e.Imports));
        if (_functionConfig.InterfaceNamespace != null)
            imports.Add(_functionConfig.InterfaceNamespace);
        if (_config.Imports != null)
            imports.AddRange(_config.Imports);
        if (_modelNamespace != null)
            imports.Add(_modelNamespace);
        if (endpoints.Find(e => e.RequestBodyType is SelectionBodyModel) != null &&
            (_config.Flavor ?? CaffoaConfig.GenerationFlavor.JsonNet) is CaffoaConfig.GenerationFlavor.JsonNet)
            imports.Add("Newtonsoft.Json.Linq");
        var extraVars = new List<AdditionalInterfaceModel>();
        if (_config.ParsePathParameters is not false || _config.ParseQueryParameters is not false)
        {
            extraVars.Add(new AdditionalInterfaceModel()
            {
                VariableName = "converter",
                ParameterType = "ICaffoaConverter",
                Initializer = "converter ?? new DefaultCaffoaConverter(_errorHandler)"
            });
        }

        var name = _functionConfig.GetFunctionName(namePrefix);
        Directory.CreateDirectory(_functionConfig.TargetFolder);
        var file = Templates.GetTemplate(_config.UseCaching is true ? "FunctionsTemplateCaching.tpl" : "FunctionsTemplate.tpl");

        var format = new Dictionary<string, object>();
        format["NAMESPACE"] = _functionConfig.Namespace;
        format["CLASSNAME"] = name;
        format["INTERFACE"] = _functionConfig.GetInterfaceName(namePrefix);
        format["IMPORTS"] = string.Join("", imports.Distinct().Select(i => $"using {i};\n"));
        format["METHODS"] = GenerateFunctionMethods(endpoints);
        format["ADDITIONAL_VARIABLES"] = string.Join("\n        ",
            extraVars.Select(it => $"private readonly {it.ParameterType} _{it.VariableName};"));
        format["ADDITIONAL_INTERFACES"] =
            string.Join("", extraVars.Select(it => $", {it.ParameterType} {it.VariableName} = null"));
        format["ADDITIONAL_INITS"] = string.Join("",
            extraVars.Select(it => $"            _{it.VariableName} = {it.Initializer};\n"));
        var formatted = file.FormatDict(format);
        File.WriteAllText(Path.Combine(_functionConfig.TargetFolder, $"{name}.generated.cs"),
            formatted.ToSystemNewLine());
    }

    private string GenerateFunctionMethods(List<EndPointModel> endpoints)
    {
        var methods = new List<string>();
        foreach (var endpoint in endpoints)
        {
            methods.Add(GenerateFunctionMethod(endpoint));
        }

        return string.Join("\n", methods);
    }

    private string GenerateFunctionMethod(EndPointModel endpoint)
    {
        var file = Templates.GetTemplate("FunctionsMethod.tpl");
        var parameters = new Dictionary<string, object>();
        parameters["PARSED_BODY"] = "";
        parameters["ACCESS_CHECK"] = "";
        var (result, variable) = GenerateResult(endpoint);
        string call;
        var noAwait = _config.AsyncArrays is true && endpoint.HasArrayResult();
        var hasParsedBody = false;
        if (endpoint is { HasRequestBody: true, RequestBodyType: SelectionBodyModel })
        {
            call = FormatSelectionCall(endpoint, variable, !noAwait);
        }
        else
        {
            if (endpoint.HasRequestBody && endpoint.RequestBodyType is SimpleBodyModel simple)
            {
                parameters["PARSED_BODY"] = endpoint.HasOptionalRequestBody(_config)
                    ? $"var parsedRequestBody = request.ContentLength is > 0 || request.Headers.ContainsKey(\"Transfer-Encoding\") ? await _jsonParser.Parse<{simple.TypeName}?>(request.Body) : default({simple.TypeName}?);\n                "
                    : $"var parsedRequestBody = await _jsonParser.Parse<{simple.TypeName}>(request.Body);\n                ";
                hasParsedBody = true;
            }
            call = FormatCall(endpoint, variable, ParseParameters(endpoint, hasParsedBody), !noAwait);
            if (_config.PerFunctionAccessCheck is true)
            {
                var accessCheck = FormatCall(endpoint,  hasParsedBody? "parsedRequestBody = " : "", ParseParameters(endpoint, hasParsedBody), true, "AccessCheck");
                parameters["ACCESS_CHECK"] = $"{accessCheck};\n                ";
            }
        }

        List<string> pathParams;
        var filteredParams = endpoint.Parameters.Where(p => !p.IsQueryParameter);
        if (_config.ParsePathParameters is not false)
            pathParams = filteredParams.Select(p => $", string {p.Name}").ToList();
        else
            pathParams = filteredParams.Select(p =>
            {
                var type = p
                    .GetTypeName(_config); // Invalid cast from 'System.String' to 'System.DateOnly' by Azure functions
                return $", {type} {p.Name}";
            }).ToList();

        if (endpoint.DurableClient && _config.UseIsolatedWorkerModel is false)
            pathParams.Add(", [DurableClient] IDurableOrchestrationClient durableClient");
        else if (endpoint.DurableClient)
            pathParams.Add(", [DurableClient] DurableTaskClient durableClient");

        parameters["RESULT_PARAMETER"] = "";
        parameters["CACHING"] = "";
        var contentTypes = endpoint.Responses.Where(r=>r.Code is >= 200 and < 300).SelectMany(r => r.ContentTypes).ToList();
        if (contentTypes.Count > 0)
        {
            parameters["RESULT_PARAMETER"] = GetResultData(endpoint, contentTypes, hasParsedBody);
            if (_config.UseCaching is true)
                parameters["CACHING"] = Templates.GetTemplate("ResultCaching.tpl");
        }
            
        
        parameters["NAME"] = endpoint.Name;
        parameters["FUNCATTRIBUTE"] = _config.UseIsolatedWorkerModel is false ? "FunctionName" : "Function";
        parameters["AUTHORIZATION_LEVEL"] = _config.AuthorizationLevel!.FirstCharUpper();
        parameters["PREFIX"] = _config.FunctionNamePrefix ?? "";
        parameters["OPERATION"] = endpoint.Operation;
        parameters["CONTENT_TYPES"] = string.Join(", ", contentTypes.Distinct().Select(ct => $"\"{ct}\""));
        parameters["STATUS_CODES"] = string.Join(", ", endpoint.Responses.Select(r => r.Code).Where(c=>c is >= 200 and < 300).Distinct());
        parameters["PATH"] = _config.RoutePrefix + endpoint.Route;
        parameters["RESULT"] = result;
        parameters["INSTANTIATION"] = _config.Disposable is true
            ? "await using var instance = _factory.Instance(request);"
            : "var instance = _factory.Instance(request);";
        parameters["QUERY_VARIABLES"] = GenerateQueryVariables(endpoint);
        parameters["CALL"] = call;
        parameters["PARAM_NAMES"] = string.Join("", pathParams);
        parameters["ADDITIONAL_ERROR_INFOS"] = string.Join("",
            endpoint.Parameters.Where(p => !p.IsQueryParameter).Select(p => $", (\"{p.Name}\", {p.Name})"));
        return file.FormatDict(parameters);
    }

    private string GetResultData(EndPointModel endpoint, List<string> contentTypes, bool hasParsedBody)
    {
        var file = Templates.GetTemplate("ResultParameter.tpl");
        var parameters = new Dictionary<string, object>();
        parameters["STATUS_CODES"] = string.Join(", ", endpoint.Responses.Select(r => r.Code).Where(c => c is >= 200 and < 300).Distinct());
        parameters["CONTENT_TYPES"] = string.Join(", ", contentTypes.Distinct().Select(ct => $"\"{ct.ToLower()}\""));
        parameters["OPERATION"] = endpoint.Operation.ToLower().FirstCharUpper();
        parameters["PATH"] = _config.RoutePrefix + endpoint.Route;
        var pathParams = endpoint.Parameters.Where(p => !p.IsQueryParameter).Select(p => $"\n                        {{ nameof({p.Name}), {p.Name} }}").ToList();
        if (pathParams.Count == 0)
            parameters["PATH_PARAMS"] = "";
        else        
            parameters["PATH_PARAMS"] = " {" + string.Join(", ", pathParams)+ "\n                    }";
        parameters["BODY"] = hasParsedBody ? ",\n                    parsedRequestBody" : "";
        return file.FormatDict(parameters);
    }

    private string GenerateQueryVariables(EndPointModel endpoint)
    {
        if (_config.ParseQueryParameters is false)
            return "";
        var parameters = new List<string>();
        foreach (var parameter in endpoint.Parameters.Where(p => p.IsQueryParameter))
        {
            var sb = new StringBuilder();
            var typeName = parameter.GetTypeName(_config);
            sb.Append($"{typeName} {parameter.VarName}Value");
            if (parameter.IsEnum && parameter.DefaultValue != null)
                sb.Append($" = {typeName}.{ModelGenerator.EnumNameForValue(parameter.DefaultValue)};");
            else if (parameter.DefaultValue != null)
                sb.Append($" = {parameter.DefaultValue}");
            else if (!parameter.Required)
                sb.Append($" = null");
            sb.Append(";\n                ");
            sb.Append($"if(request.Query.TryGetValue(\"{parameter.Name}\", out var {parameter.VarName}QueryValue))");
            sb.Append("\n                    ");
            sb.Append($"{parameter.VarName}Value = ");
            sb.Append(FormatConversion(parameter.GetTypeName(_config).Trim('?'), $"{parameter.VarName}QueryValue",
                parameter.VarName, parameter.IsEnum, parameter.ArrayType, parameter.InnerType));
            sb.Append(";\n                ");
            if (parameter.Required && parameter.DefaultValue is null)
            {
                sb.Append("else\n                    ");
                sb.Append($"throw _errorHandler.RequiredQueryParameterMissing(\"{parameter.Name}\");");
                sb.Append("\n                ");
            }

            parameters.Add(sb.ToString());
        }

        return string.Join("", parameters);
    }

    private static string FormatCall(EndPointModel endpoint, string variable, IEnumerable<string> parameters, bool addAwait, string suffix = "")
    {
        var callParams = string.Join(", ", parameters);
        var awaitStr = addAwait ? "await " : "";
        return $"{variable}{awaitStr}instance.{endpoint.Alias ?? endpoint.Name}{suffix}Async({callParams})";
    }

    private string FormatSelectionCall(EndPointModel endpoint, string variable, bool useAwait)
    {
        var model = endpoint.RequestBodyType as SelectionBodyModel;
        var file = Templates.GetTemplate("FunctionsSwitchMethod.tpl");
        var parameter = new Dictionary<string, object>();
        var cases = new List<string>();
        var callParams = BuildCallParameterList(endpoint);
        foreach (var (key, type) in model!.Mapping)
        {
            var caseParams = new List<string>(callParams);
            caseParams.Add($"_jsonParser.ToObject<{type}>(jsonToken)");
            if (_config.ParseQueryParameters is not false)
            {
                caseParams.AddRange(endpoint.QueryParameters().Select(p => $"{p.VarName}Value"));
            }

            if (_config.WithCancellation is not false)
            {
                caseParams.Add("request.HttpContext.RequestAborted");
            }

            var call = FormatCall(endpoint, "", caseParams, false);
            cases.Add($"\"{key.ToLower()}\" => {call}");
        }

        parameter["VARNAME"] = useAwait ? "var task = " : variable;
        parameter["AWAIT"] = useAwait ? $";\n                {variable}await task" : "";
        parameter["DISC"] = model.Disriminator;
        parameter["CASES_ALLOWED_VALUES"] = string.Join(", ", model.Mapping.Keys.Select(k => $"\"{k}\""));
        parameter["CASES"] = string.Join("\n                    ", cases.Select(c => $"{c},"));
        parameter["GENERIC_TYPE"] = _config.GetBasicGenericType();
        parameter["DISC_READ"] = _config.Flavor switch
        {
            CaffoaConfig.GenerationFlavor.SystemTextJson => $"jsonToken?.GetProperty(\"{model.Disriminator}\").GetString()?.ToLower()",
            _ => $"jsonToken[\"{model.Disriminator}\"]?.ToString()?.ToLower()"
        };
        return file.FormatDict(parameter);
    }

    private IEnumerable<string> ParseParameters(EndPointModel endpoint, bool hasParsedBody = false)
    {
        var callParams = BuildCallParameterList(endpoint);
        if(hasParsedBody)
            callParams.Add("parsedRequestBody");
        else if (endpoint.HasRequestBody && endpoint.RequestBodyType is SimpleBodyModel simple)
            callParams.Add($"var parsedRequestBody = await _jsonParser.Parse<{simple.TypeName}>(request.Body)");
        else if (endpoint.HasRequestBody)
            callParams.Add("request.Body");
        if (_config.ParseQueryParameters is not false)
        {
            callParams.AddRange(endpoint.QueryParameters().Select(p => $"{p.VarName}Value"));
        }

        if (_config.WithCancellation is not false)
        {
            callParams.Add("request.HttpContext.RequestAborted");
        }

        return callParams;
    }

    private List<string> BuildCallParameterList(EndPointModel endpoint)
    {
        var filtered = endpoint.Parameters.Where(p => !p.IsQueryParameter).ToList();
        List<string> result;
        if (_config.ParsePathParameters is not false)
            result = filtered.Select(p => FormatConversion(p.GetTypeName(_config), p.Name, p.Name, p.IsEnum, p.ArrayType, p.InnerType)).ToList();
        else
            result = filtered.Select(p => p.Name).ToList();
        if (_config.PassTags is true)
        {
            var tags = string.Join(", ", endpoint.Tags.Quote());
            result.Insert(0, $"new string[] {{ {tags} }}");
        }

        if (endpoint.DurableClient)
            result.Insert(0, "durableClient");
        return result;
    }

    private string FormatConversion(string typeName, string variableName, string objectName, bool isEnum,
        ParameterArrayType arrayType, string? innerType)
    {
        if (typeName == "string")
            return $"{variableName}";
        if (typeName == "DateOnly" && _config.UseDateOnly is true)
            return $"_converter.ParseDateOnly({variableName}, \"{objectName}\")";
        if (typeName == "DateOnly")
            return $"_converter.ParseDate({variableName}, \"{objectName}\")";
        if (typeName == "TimeOnly" && _config.UseDateOnly is true)
            return $"_converter.ParseTimeOnly({variableName}, \"{objectName}\")";
        if (typeName == "TimeOnly")
            return $"_converter.ParseTimeSpan({variableName}, \"{objectName}\")";
        if (typeName == "DateTimeOffset")
            return $"_converter.ParseDateTime({variableName}, \"{objectName}\")";
        if (typeName == "Guid")
            return $"_converter.ParseGuid({variableName}, \"{objectName}\")";
        if (isEnum)
            return $"_converter.ParseEnum<{typeName}>({variableName}, \"{objectName}\")";
        if (arrayType == ParameterArrayType.EnumArray)
            return $"_converter.ParseEnumArray<{innerType}>(_jsonParser, {variableName}, \"{objectName}\")";
        if (arrayType == ParameterArrayType.StringArray)
            return $"{variableName}.ToArray()";
        if (arrayType == ParameterArrayType.IntArray)
            return $"{variableName}.ToArray()";
        return $"_converter.Parse<{typeName}>({variableName}, \"{objectName}\")";
    }


    private (string, string) GenerateResult(EndPointModel endpoint)
    {
        var handlerCall = _config.UseCaching is true ? "await _cachingHandler" : "_resultHandler";
        var codes = new List<int>();
        string? typeName = null;
        foreach (var response in endpoint.Responses)
        {
            if (response.Code is < 200 or >= 300)
                continue;
            codes.Add(response.Code);
            if (typeName != null && typeName != response.TypeName)
            {
                return ($"{handlerCall}.Handle(result)", "var result = ");
            }

            typeName = response.TypeName;
            if (response.Unknown)
                return ($"{handlerCall}.Handle(result)", "var result = ");
        }

        if (codes.Count == 0)
            return ($"{handlerCall}.Handle(result)", "var result = ");
        if (codes.Count == 1 && typeName is null)
            return ($"{handlerCall}.StatusCode({codes[0]})", "");
        if (codes.Count == 1)
            return ($"{handlerCall}.Result(result, {codes[0]}, caffoaResultParameter)",
                "var result = ");
        if (typeName is null)
            return ($"{handlerCall}.StatusCode(result)", "var result = ");
        return ($"{handlerCall}.Result(result, code, caffoaResultParameter)",
            "var (result, code) = ");
    }
}