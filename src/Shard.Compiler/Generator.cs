using System.Text.Json;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Shard.Compiler;
public static class Generator
{
    public static void Write(string path,string source)
    {Directory.CreateDirectory(Path.GetDirectoryName(path)!);if(!File.Exists(path)||File.ReadAllText(path)!=source)File.WriteAllText(path,source);}
    public static string PageName(string key)=>"Page_"+Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(key)))[..16];
    public static void Extract(string root,string output)
    {
        var relative=Path.GetRelativePath(root,output).Replace('\\','/');
        if(Path.IsPathRooted(relative)||relative.StartsWith("..")||!relative.StartsWith("obj/"))throw new ArgumentException("Generated output must be under project obj/.");
        Directory.CreateDirectory(output);var pages=new List<object>();var routes=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var active=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var file in Directory.GetFiles(Path.Combine(root,"apps"),"*.shard",SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            void Fail(string message)=>throw new ArgumentException($"{file}(1,1): error SHARD001: {message}");
            var source=File.ReadAllText(file);ServerSource parsed;
            try{parsed=Parser.Split(source);}catch(ArgumentException e){Fail(e.Message);throw;}
            var declaration=Parser.Class(parsed.Members);
            if(declaration.SyntaxTree.GetDiagnostics().Any(d=>d.Severity==DiagnosticSeverity.Error))Fail("Invalid C# member declarations.");
            var methods=declaration.Members.OfType<MethodDeclarationSyntax>().ToArray();
            var load=methods.Where(m=>m.Identifier.ValueText=="Load").ToArray();
            if(load.Length>1)Fail("Only one Load is allowed.");
            foreach(var method in methods.Where(m=>m.Identifier.ValueText=="Load"||IsAction(m)))
            {
                if(!method.Modifiers.Any(SyntaxKind.PublicKeyword)||method.Modifiers.Any(SyntaxKind.StaticKeyword)||method.TypeParameterList is not null)Fail("Load/Action must be public non-generic instance methods.");
                if(method.ReturnType.ToString() is "object" or "dynamic" or "void"||method.ReturnType.ToString().Contains("<object>"))Fail("Use an explicit DTO or ShardResult return type.");
            }
            var actions=methods.Where(IsAction).ToArray();
            if(actions.GroupBy(m=>JsonNamingPolicy.CamelCase.ConvertName(m.Identifier.ValueText)).Any(g=>g.Count()>1))Fail("Action overloads or normalized name collisions are not allowed.");
            if(actions.Any(m=>JsonNamingPolicy.CamelCase.ConvertName(m.Identifier.ValueText)=="useActions"))Fail("Action name useActions is reserved for the generated helper.");
            if(declaration.Members.OfType<FieldDeclarationSyntax>().Any(f=>f.Modifiers.Any(SyntaxKind.StaticKeyword)&&!f.Modifiers.Any(SyntaxKind.ConstKeyword)))Fail("Static page fields are not supported.");
            if(declaration.Members.OfType<PropertyDeclarationSyntax>().Any(p=>p.Modifiers.Any(SyntaxKind.StaticKeyword)&&p.AccessorList?.Accessors.Any(a=>a.IsKind(SyntaxKind.SetAccessorDeclaration)||a.IsKind(SyntaxKind.InitAccessorDeclaration))==true))Fail("Mutable static page properties are not supported.");
            var key=Path.GetRelativePath(Path.Combine(root,"apps"),file).Replace('\\','/')[..^6].ToLowerInvariant();var segments=key.Split('/');
            if(segments.Any(s=>s=="_actions"||!Regex.IsMatch(s,@"^(?:[a-z][a-z0-9_-]*|\[[a-z][a-z0-9_]*\])$")))Fail("Unsupported route segment.");
            if(segments.Where(s=>s.StartsWith('[')).GroupBy(s=>s).Any(g=>g.Count()>1))Fail("Repeated route parameter.");
            var routeParts=segments.Last()=="index"?segments[..^1]:segments;
            var route="/"+string.Join('/',routeParts.Select(s=>s.StartsWith('[')?"{"+s[1..^1]+"}":s));
            if(!routes.Add(Regex.Replace(route,@"\{[^}]+\}","{}")))Fail("Duplicate normalized route: "+route);
            var name=PageName(key);var codePath=Path.Combine(output,name+".g.cs");var component=name+".svelte";
            var line=source[..parsed.Start].Count(c=>c=='\n')+1;
            Write(codePath,"#nullable enable\n"+string.Join('\n',parsed.Usings)+"\nnamespace Shard.Generated;\n[global::Shard.AspNetCore.ShardPage("+JsonSerializer.Serialize(route)+", "+JsonSerializer.Serialize(key)+")]\npublic sealed class "+name+" : global::Shard.AspNetCore.ShardPageBase {\n#line "+line+" \""+file.Replace('\\','/')+"\"\n"+parsed.Members+"\n#line default\n}\n");
            Write(Path.Combine(output,component),parsed.Frontend);active.Add(codePath);active.Add(Path.Combine(output,component));
            pages.Add(new{key,route,component,type="Shard.Generated."+name,source=Path.GetRelativePath(root,file).Replace('\\','/')});
        }
        foreach(var old in Directory.GetFiles(output).Where(p=>p.EndsWith(".g.cs")||p.EndsWith(".svelte")))if(!active.Contains(old))File.Delete(old);
        Write(Path.Combine(output,"pages.json"),JsonSerializer.Serialize(pages));Console.WriteLine($"Shard: extracted {pages.Count} page(s).");
    }
    static bool IsAction(MethodDeclarationSyntax method)=>method.AttributeLists.SelectMany(a=>a.Attributes).Any(a=>a.Name.ToString().Split('.').Last() is "Action" or "ActionAttribute");
}
