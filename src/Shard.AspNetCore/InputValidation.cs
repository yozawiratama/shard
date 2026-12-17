using System.Collections;
using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
namespace Shard.AspNetCore;
internal static class InputValidation
{
    public static Dictionary<string,string> Validate(object input)
    {
        var errors=new Dictionary<string,string>();var visited=new HashSet<object>(ReferenceEqualityComparer.Instance);
        void Visit(object? value,string path,int depth)
        {
            if(value is null||value is string||value.GetType().IsPrimitive||value.GetType().IsEnum||value.GetType().Namespace=="System"||!visited.Add(value))return;
            if(depth>16){errors[path.Length==0?"_form":path]="Input nesting exceeds the supported depth.";return;}
            if(value is IDictionary dictionary){foreach(DictionaryEntry pair in dictionary)Visit(pair.Value,path+"["+pair.Key+"]",depth+1);return;}
            if(value is IEnumerable list){var index=0;foreach(var item in list)Visit(item,path+"["+index+++"]",depth+1);return;}
            var type=value.GetType();var results=new List<ValidationResult>();Validator.TryValidateObject(value,new ValidationContext(value),results,true);
            string Name(string member)=>type.GetProperty(member)?.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name??JsonNamingPolicy.CamelCase.ConvertName(member);
            foreach(var result in results)foreach(var member in result.MemberNames.DefaultIfEmpty("_form")){var key=(path.Length==0?"":path+".")+(member=="_form"?member:Name(member));errors.TryAdd(key,result.ErrorMessage??"Invalid value.");}
            // Annotations on a positional record parameter count for its property, so [property: ...] is not needed.
            foreach(var parameter in type.GetConstructors().OrderByDescending(c=>c.GetParameters().Length).FirstOrDefault()?.GetParameters()??[])
            {
                var property=parameter.Name is null?null:type.GetProperty(parameter.Name);if(property is null)continue;
                var owned=property.GetCustomAttributes<ValidationAttribute>().Select(a=>a.GetType()).ToHashSet();
                foreach(var attribute in parameter.GetCustomAttributes<ValidationAttribute>().Where(a=>!owned.Contains(a.GetType())))
                {
                    var result=attribute.GetValidationResult(property.GetValue(value),new ValidationContext(value){MemberName=property.Name,DisplayName=parameter.GetCustomAttribute<DisplayAttribute>()?.GetName()??property.Name});
                    if(result!=ValidationResult.Success)errors.TryAdd((path.Length==0?"":path+".")+Name(property.Name),result?.ErrorMessage??"Invalid value.");
                }
            }
            foreach(var property in type.GetProperties().Where(p=>p.GetMethod?.IsPublic==true&&!p.GetMethod.IsStatic&&p.GetIndexParameters().Length==0&&p.GetCustomAttribute<JsonIgnoreAttribute>()?.Condition!=JsonIgnoreCondition.Always))Visit(property.GetValue(value),(path.Length==0?"":path+".")+Name(property.Name),depth+1);
        }
        Visit(input,"",0);return errors;
    }
}
