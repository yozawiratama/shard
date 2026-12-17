using System.Collections;
using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Shard.AspNetCore;

internal enum ParameterKind { Cancellation, Service, Value, Dto }
internal sealed record BoundParameter(ParameterInfo Info, ParameterKind Kind, string Name, bool Nullable, ValidationAttribute[] Validators, string Display);

/// <summary>
/// How one Load/Action method receives its arguments. The rule is static and mirrors
/// Shard.Compiler/Contracts.cs: plain values and records are request input, everything
/// else is a service. Request data is never bound into a type chosen by DI registration.
/// </summary>
internal sealed class MethodPlan
{
    public MethodInfo Method { get; }
    public BoundParameter[] Parameters { get; }
    public BoundParameter? Dto { get; }
    public BoundParameter[] Values { get; }
    public (string Key, Type Type)[] FormFields { get; }

    public MethodPlan(MethodInfo method, string owner, bool allowInput, IServiceProviderIsService? services)
    {
        Method = method;
        var nullability = new NullabilityInfoContext();
        Parameters = method.GetParameters().Select(p =>
        {
            var kind = Kind(p);
            var nullable = System.Nullable.GetUnderlyingType(p.ParameterType) is not null || !p.ParameterType.IsValueType && nullability.Create(p).WriteState == NullabilityState.Nullable;
            var display = p.GetCustomAttribute<DisplayAttribute>()?.GetName() ?? char.ToUpperInvariant(p.Name![0]) + p.Name[1..];
            return new BoundParameter(p, kind, JsonNamingPolicy.CamelCase.ConvertName(p.Name!), nullable, p.GetCustomAttributes<ValidationAttribute>().ToArray(), display);
        }).ToArray();
        var where = owner + "." + method.Name;
        var dtos = Parameters.Where(p => p.Kind == ParameterKind.Dto).ToArray();
        Values = Parameters.Where(p => p.Kind == ParameterKind.Value).ToArray();
        if (!allowInput && (dtos.Length > 0 || Values.Length > 0)) throw new InvalidOperationException(where + " takes services only; read route values with Route and put input on an Action.");
        if (dtos.Length > 1) throw new InvalidOperationException(where + ": an Action supports one input record.");
        if (dtos.Length == 1 && Values.Length > 0) throw new InvalidOperationException(where + ": Action input is either one record or plain parameters, not both.");
        if (Values.GroupBy(p => p.Name).Any(g => g.Count() > 1)) throw new InvalidOperationException(where + ": Action parameter names collide.");
        Dto = dtos.FirstOrDefault();
        foreach (var parameter in Parameters.Where(p => p.Kind == ParameterKind.Service && p.Info.GetCustomAttribute<FromServicesAttribute>() is null))
            if (services is not null && !services.IsService(parameter.Info.ParameterType))
                throw new InvalidOperationException(where + ": parameter '" + parameter.Info.Name + "' (" + parameter.Info.ParameterType + ") is not a registered service. Request input must be a plain value or a record; register the service or change the type.");
        FormFields = Dto is not null
            ? Dto.Info.ParameterType.GetProperties().Select(p => (p.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name ?? JsonNamingPolicy.CamelCase.ConvertName(p.Name), p.PropertyType)).ToArray()
            : Values.Select(p => (p.Name, p.Info.ParameterType)).ToArray();
    }

    public bool HasInput => Dto is not null || Values.Length > 0;

    static ParameterKind Kind(ParameterInfo p)
    {
        var type = p.ParameterType;
        if (type == typeof(CancellationToken)) return ParameterKind.Cancellation;
        if (p.GetCustomAttribute<FromServicesAttribute>() is not null) return ParameterKind.Service;
        if (Simple(type) || type != typeof(string) && typeof(IEnumerable).IsAssignableFrom(type)) return ParameterKind.Value;
        if (type.IsValueType || type.GetMethod("<Clone>$", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) is not null) return ParameterKind.Dto;
        return ParameterKind.Service;
    }
    static bool Simple(Type type)
    {
        type = System.Nullable.GetUnderlyingType(type) ?? type;
        return type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(decimal) || type == typeof(Guid) || type == typeof(DateOnly) || type == typeof(TimeOnly) || type == typeof(DateTime) || type == typeof(DateTimeOffset);
    }

    /// <summary>Binds plain parameters from a JSON object: unknown fields and missing required fields are rejected.</summary>
    public Dictionary<string, object?> BindValues(byte[] json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new BadHttpRequestException("Input must be an object.");
        foreach (var property in root.EnumerateObject())
            if (!Values.Any(p => p.Name == property.Name)) throw new BadHttpRequestException("Unknown input field.");
        var values = new Dictionary<string, object?>();
        foreach (var parameter in Values)
        {
            if (!root.TryGetProperty(parameter.Name, out var element))
            {
                if (parameter.Info.HasDefaultValue) values[parameter.Name] = parameter.Info.DefaultValue;
                else if (parameter.Nullable) values[parameter.Name] = null;
                else throw new BadHttpRequestException("Missing input field.");
            }
            else if (element.ValueKind == JsonValueKind.Null) values[parameter.Name] = parameter.Nullable ? null : throw new BadHttpRequestException("Input field cannot be null.");
            else values[parameter.Name] = element.Deserialize(parameter.Info.ParameterType, ShardJson.Options);
        }
        return values;
    }

    public Dictionary<string, string> ValidateValues(object page, Dictionary<string, object?> values)
    {
        var errors = new Dictionary<string, string>();
        foreach (var parameter in Values)
            foreach (var validator in parameter.Validators)
            {
                var result = validator.GetValidationResult(values[parameter.Name], new ValidationContext(page) { MemberName = parameter.Name, DisplayName = parameter.Display });
                if (result != ValidationResult.Success) { errors.TryAdd(parameter.Name, result?.ErrorMessage ?? "Invalid value."); break; }
            }
        return errors;
    }

    public object?[] Arguments(HttpContext context, object? dto, Dictionary<string, object?>? values) => Parameters.Select(p => p.Kind switch
    {
        ParameterKind.Cancellation => (object?)context.RequestAborted,
        ParameterKind.Service => context.RequestServices.GetRequiredService(p.Info.ParameterType),
        ParameterKind.Dto => dto ?? throw new BadHttpRequestException("Missing input."),
        _ => values is not null && values.TryGetValue(p.Name, out var value) ? value : throw new BadHttpRequestException("Missing input.")
    }).ToArray();
}
