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
        Directory.CreateDirectory(output);var pages=new List<object>();object? layout=null;var routes=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var active=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var file in Directory.GetFiles(Path.Combine(root,"apps"),"*.shard",SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            void FailAt(int line,int column,string message)=>throw new ArgumentException($"{file}({line},{column}): error SHARD001: {message}");
            void Fail(string message)=>FailAt(1,1,message);
            var source=File.ReadAllText(file);ServerSource parsed;
            try{parsed=Parser.Split(source);}catch(ArgumentException e){var (at,text)=ShardSyntax.Located(e.Message);FailAt(at,1,text);throw;}
            var declaration=Parser.Class(parsed.Members);
            var syntaxError=declaration.SyntaxTree.GetDiagnostics().FirstOrDefault(d=>d.Severity==DiagnosticSeverity.Error);
            if(syntaxError is not null)
            {
                // Point at the .shard position of the first C# syntax error (Parser.Class wraps members in "class Page {\n").
                var member=syntaxError.Location.SourceSpan.Start-"class Page {\n".Length;
                var offset=Math.Clamp(parsed.Map is null?parsed.Start+member:parsed.Map.ToSource(member)??parsed.Start,0,source.Length);
                var before=source[..offset];
                FailAt(before.Count(c=>c=='\n')+1,offset-before.LastIndexOf('\n'),"Invalid C# member declarations: "+syntaxError.GetMessage());
            }
            var methods=declaration.Members.OfType<MethodDeclarationSyntax>().ToArray();
            var load=methods.Where(m=>m.Identifier.ValueText=="Load").ToArray();
            if(load.Length>1)Fail("Only one Load is allowed.");
            // @load returns the page's record named Data.
            if(load.Any(m=>m.ReturnType.ToString().EndsWith("Task<Data>",StringComparison.Ordinal))&&!declaration.Members.OfType<TypeDeclarationSyntax>().Any(t=>t.Identifier.ValueText=="Data"))
                Fail("@load returns a record named Data; declare it in @{ }, for example public record Data(string Title);");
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
            var isLayout=key=="_layout";
            if(!isLayout&&segments.Last()=="_layout")Fail("Only apps/_Layout.shard (the root layout) is supported.");
            if(isLayout&&actions.Length>0)Fail("_Layout.shard cannot declare actions.");
            if(isLayout&&parsed.Attributes.Length>0)Fail("_Layout.shard cannot declare @attribute; authorize pages explicitly.");
            foreach(var attribute in parsed.Attributes)
            {
                var unit=SyntaxFactory.ParseCompilationUnit(attribute.Text+" class X{}");
                if(unit.GetDiagnostics().Any(d=>d.Severity==DiagnosticSeverity.Error)||!unit.DescendantNodes().OfType<AttributeSyntax>().Any())Fail("Invalid @attribute: "+attribute.Text);
                if(unit.DescendantNodes().OfType<AttributeSyntax>().Any(a=>a.Name.ToString().Split('.').Last() is "AllowAnonymous" or "AllowAnonymousAttribute"))Fail("Page-level [AllowAnonymous] is not supported; mark Load and each Action explicitly.");
            }
            if(!isLayout&&segments.Any(s=>s=="_actions"||!Regex.IsMatch(s,@"^(?:[a-z][a-z0-9_-]*|\[[a-z][a-z0-9_]*\])$")))Fail("Unsupported route segment.");
            if(segments.Where(s=>s.StartsWith('[')).GroupBy(s=>s).Any(g=>g.Count()>1))Fail("Repeated route parameter.");
            var routeParts=isLayout?[]:segments.Last()=="index"?segments[..^1]:segments;
            var route="/"+string.Join('/',routeParts.Select(s=>s.StartsWith('[')?"{"+s[1..^1]+"}":s));
            if(!isLayout&&!routes.Add(Regex.Replace(route,@"\{[^}]+\}","{}")))Fail("Duplicate normalized route: "+route);
            var marker=isLayout?"[global::Shard.AspNetCore.ShardLayout]":"[global::Shard.AspNetCore.ShardPage("+JsonSerializer.Serialize(route)+", "+JsonSerializer.Serialize(key)+")]";
            var name=isLayout?"Layout_root":PageName(key);var codePath=Path.Combine(output,name+".g.cs");var component=name+".svelte";
            var line=source[..parsed.Start].Count(c=>c=='\n')+1;
            Write(codePath,"#nullable enable\n"+Parser.UsingPrelude(parsed.Usings)+string.Join('\n',parsed.Usings)+"\nnamespace Shard.Generated;\n"+Parser.AttributeLines(parsed.Attributes,file)+marker+"\n"+(parsed.Map is null?"":"#pragma warning disable CS1998, CS0162\n")+"public sealed class "+name+" : global::Shard.AspNetCore.ShardPageBase {\n#line "+line+" \""+file.Replace('\\','/')+"\"\n"+(parsed.Map is null?parsed.Members:SpanDirectives(parsed.Members,parsed.Map,source,line,file.Replace('\\','/')))+"\n#line default\n}\n");
            Write(Path.Combine(output,component),parsed.Frontend);active.Add(codePath);active.Add(Path.Combine(output,component));
            if(isLayout)layout=new{component,type="Shard.Generated."+name,source=Path.GetRelativePath(root,file).Replace('\\','/')};
            else pages.Add(new{key,route,component,type="Shard.Generated."+name,source=Path.GetRelativePath(root,file).Replace('\\','/')});
        }
        var layoutPath=Path.Combine(output,"layout.json");if(layout is null)File.Delete(layoutPath);else Write(layoutPath,JsonSerializer.Serialize(layout));
        foreach(var old in Directory.GetFiles(output).Where(p=>p.EndsWith(".g.cs")||p.EndsWith(".svelte")))if(!active.Contains(old))File.Delete(old);
        Write(Path.Combine(output,"pages.json"),JsonSerializer.Serialize(pages));Console.WriteLine($"Shard: extracted {pages.Count} page(s).");
    }
    // User code that shares a line with a rewritten header sits at another column in the
    // generated file; an enhanced #line (C# 10) maps that span back to its exact .shard position.
    static string SpanDirectives(string members,SourceMap map,string source,int firstLine,string file)
    {
        (int Line,int Column) At(string text,int offset){var before=text[..offset];return (before.Count(c=>c=='\n'),offset-before.LastIndexOf('\n'));}
        var lines=members.Split('\n');var starts=new int[lines.Length];for(int i=1;i<lines.Length;i++)starts[i]=starts[i-1]+lines[i-1].Length+1;
        var output=new System.Text.StringBuilder();
        for(var i=0;i<lines.Length;i++)
        {
            var end=starts[i]+lines[i].Length;
            var shifted=map.Segments.FirstOrDefault(s=>s.Output>=starts[i]&&s.Output<=end&&s.Length>0&&At(source,s.Source).Column!=s.Output-starts[i]+1);
            if(shifted is null){output.Append(lines[i]).Append('\n');continue;}
            var from=At(source,shifted.Source);var to=At(source,shifted.Source+shifted.Length);
            output.Append("#line ("+(from.Line+1)+", "+from.Column+") - ("+(to.Line+1)+", "+to.Column+") "+(shifted.Output-starts[i])+" \""+file+"\"\n");
            var last=i+members.Substring(shifted.Output,shifted.Length).Count(c=>c=='\n');
            for(var j=i;j<=last&&j<lines.Length;j++)output.Append(lines[j]).Append('\n');
            output.Append("#line "+(firstLine+last+1)+" \""+file+"\"\n");i=last;
        }
        return output.ToString().TrimEnd('\n');
    }
    static bool IsAction(MethodDeclarationSyntax method)=>method.AttributeLists.SelectMany(a=>a.Attributes).Any(a=>a.Name.ToString().Split('.').Last() is "Action" or "ActionAttribute");
}
