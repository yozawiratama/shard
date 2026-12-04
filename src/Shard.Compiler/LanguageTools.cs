using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Shard.Compiler;
public static class LanguageTools
{
    static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web);
    public static async Task Serve(string project)
    {
        while(await Console.In.ReadLineAsync() is string line)
        {
            try{var request=JsonSerializer.Deserialize<Request>(line,Json)??throw new ArgumentException("Missing request.");Console.WriteLine(JsonSerializer.Serialize(Analyze(project,request),Json));}
            catch(Exception error){Console.WriteLine(JsonSerializer.Serialize(new{error=error.Message},Json));}
        }
    }
    public sealed record Request(string File,string Text,int Position,string Operation="completion");
    static object Analyze(string project,Request request)
    {
        var file=Path.GetFullPath(request.File);var relative=Path.GetRelativePath(project,file);
        if(Path.IsPathRooted(relative)||relative.StartsWith(".."))throw new ArgumentException("File is outside this project.");
        ServerSource parsed;
        try{parsed=Parser.Split(request.Text);}catch(ArgumentException e){return new{serverEnd=request.Text.Length,frontend="",diagnostics=new[]{new{line=0,column=0,length=2,message=e.Message}},completions=Array.Empty<object>(),definitions=Array.Empty<object>()};}
        if(request.Operation=="projection")return new{serverEnd=parsed.End,frontend=parsed.Frontend,diagnostics=Array.Empty<object>()};
        var sourceLine=request.Text[..parsed.Start].Count(c=>c=='\n')+1;
        var prefix="using System;using System.Collections.Generic;using System.Linq;using System.Threading;using System.Threading.Tasks;using Shard.AspNetCore;\n"+string.Join('\n',parsed.Usings)+"\nnamespace Shard.Generated; public sealed class EditorPage : ShardPageBase {\n#line "+sourceLine+" \""+file.Replace('\\','/')+"\"\n";
        var tree=CSharpSyntaxTree.ParseText(prefix+parsed.Members+"\n#line default\n}",path:file);
        var trees=new List<SyntaxTree>{tree};
        foreach(var cs in Directory.EnumerateFiles(project,"*.cs",SearchOption.AllDirectories).Where(p=>!Path.GetRelativePath(project,p).Replace('\\','/').Split('/').Any(s=>s is "obj" or "bin" or "node_modules" or ".git")))trees.Add(CSharpSyntaxTree.ParseText(File.ReadAllText(cs),path:cs));
        var referencePaths=((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")??"").Split(Path.PathSeparator).Where(File.Exists).ToList();
        var bin=Path.Combine(project,"bin");
        if(Directory.Exists(bin))
        {
            var output=Directory.EnumerateFiles(bin,"*.runtimeconfig.json",SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            if(output is not null)referencePaths.AddRange(Directory.GetFiles(Path.GetDirectoryName(output)!,"*.dll"));
        }
        var references=referencePaths.Distinct(StringComparer.OrdinalIgnoreCase).GroupBy(Path.GetFileName,StringComparer.OrdinalIgnoreCase).Select(g=>MetadataReference.CreateFromFile(g.First())).ToArray();
        var compilation=CSharpCompilation.Create("ShardEditor",trees,references,new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var model=compilation.GetSemanticModel(tree,true);var syntax=tree.GetRoot();
        var position=Math.Clamp(prefix.Length+request.Position-parsed.Start,prefix.Length,Math.Min(prefix.Length+parsed.Members.Length,syntax.FullSpan.End-1));
        var token=syntax.FindToken(Math.Max(0,position-1));
        var diagnostics=compilation.GetDiagnostics().Where(d=>d.Location.SourceTree==tree&&d.Severity==DiagnosticSeverity.Error).Select(d=>{var location=d.Location.GetMappedLineSpan();return new{line=location.StartLinePosition.Line,column=location.StartLinePosition.Character,length=Math.Max(1,d.Location.SourceSpan.Length),message=d.GetMessage()};}).ToArray();
        ITypeSymbol? container=null;
        var access=token.Parent?.AncestorsAndSelf().OfType<MemberAccessExpressionSyntax>().FirstOrDefault();
        if(access is not null)container=model.GetTypeInfo(access.Expression).Type;
        var symbols=container is not null?container.GetMembers().Where(s=>s.DeclaredAccessibility==Accessibility.Public):model.LookupSymbols(position);
        var completions=symbols.Where(s=>!s.IsImplicitlyDeclared&&s.CanBeReferencedByName).GroupBy(s=>s.Name).Take(500).Select(g=>new{label=g.Key,detail=g.First().ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat),kind=g.First().Kind.ToString()}).ToArray();
        ISymbol? symbol=null;
        foreach(var node in token.Parent?.AncestorsAndSelf()??Enumerable.Empty<SyntaxNode>())
        {symbol=model.GetSymbolInfo(node).Symbol??model.GetDeclaredSymbol(node);if(symbol is not null)break;}
        object Location(Location location){var mapped=location.GetMappedLineSpan();return new{file=mapped.Path,line=mapped.StartLinePosition.Line,column=mapped.StartLinePosition.Character,length=Math.Max(1,location.SourceSpan.Length)};}
        var definitions=symbol?.Locations.Where(l=>l.IsInSource).Select(Location).ToArray()??Array.Empty<object>();
        var edits=new List<object>();
        if(request.Operation=="rename"&&symbol is not null)
        {
            foreach(var candidate in trees)
            {
                var candidateModel=compilation.GetSemanticModel(candidate,true);
                foreach(var identifier in candidate.GetRoot().DescendantTokens().Where(t=>t.IsKind(SyntaxKind.IdentifierToken)&&t.ValueText==symbol.Name))
                {
                    if(identifier.Parent is null)continue;
                    var found=candidateModel.GetSymbolInfo(identifier.Parent).Symbol??candidateModel.GetDeclaredSymbol(identifier.Parent);
                    if(SymbolEqualityComparer.Default.Equals(found,symbol))edits.Add(Location(identifier.GetLocation()));
                }
            }
        }
        return new{serverEnd=parsed.End,frontend=parsed.Frontend,diagnostics,completions,definitions,hover=symbol?.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat),edits};
    }
}
