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
        // The editor speaks UTF-8; the Windows console default (an OEM code page) would split "—" into three characters.
        var input=new StreamReader(Console.OpenStandardInput(),new System.Text.UTF8Encoding(false));
        Console.OutputEncoding=new System.Text.UTF8Encoding(false);
        while(await input.ReadLineAsync() is string line)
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
        if(request.Operation=="format"){var formatted=ShardFormat.Format(request.Text);return new{text=formatted?.Text,markupStart=formatted?.MarkupStart??-1};}
        if(request.Operation=="folding")return new{folds=ShardDeclarations.Folds(request.Text).Select(f=>new{start=f.Start,end=f.End}).ToArray()};
        // Declaration headers are Shard, not C#: they are answered from the text, also while the page does not parse yet.
        var site=request.Operation is "completion" or "hover" or "definition" or "rename"?ShardDeclarations.Find(request.Text,request.Position):null;
        if(site is not null&&request.Operation=="completion")
            return new{serverEnd=int.MaxValue,frontend="",diagnostics=Array.Empty<object>(),completions=ShardDeclarations.Completions(site).Select(c=>new{label=c.Label,detail=c.Detail,snippet=c.Snippet,start=site.WordStart,length=site.WordLength}).ToArray(),definitions=Array.Empty<object>()};
        ServerSource parsed;
        try{parsed=Parser.Split(request.Text);}catch(ArgumentException e){var (at,text)=ShardSyntax.Located(e.Message);return new{serverEnd=request.Text.Length,frontend="",diagnostics=new[]{new{line=at-1,column=0,length=Math.Max(2,request.Text.Split('\n').ElementAtOrDefault(at-1)?.TrimEnd('\r').Length??2),message=text}},completions=Array.Empty<object>(),definitions=Array.Empty<object>()};}
        // The Svelte side resolves the page's own module through its route key.
        var apps=Path.GetRelativePath(Path.Combine(project,"apps"),file).Replace('\\','/');
        var frontend=apps.StartsWith("..")||!apps.EndsWith(".shard",StringComparison.OrdinalIgnoreCase)?parsed.Frontend:Parser.ResolveSelfImport(parsed.Frontend,apps[..^6].ToLowerInvariant());
        if(request.Operation=="projection")return new{serverEnd=parsed.End,frontend,diagnostics=Array.Empty<object>()};
        var sourceLine=request.Text[..parsed.Start].Count(c=>c=='\n')+1;
        var prefix=Parser.UsingPrelude(parsed.Usings)+"\n"+string.Join('\n',parsed.Usings)+"\nnamespace Shard.Generated;\n"+Parser.AttributeLines(parsed.Attributes,file)+(parsed.Map is null?"":"#pragma warning disable CS1998, CS0162\n")+"public sealed class EditorPage : ShardPageBase {\n#line "+sourceLine+" \""+file.Replace('\\','/')+"\"\n";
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
        // With Shard declarations, positions go through the source map of verbatim spans.
        var member=parsed.Map is null?request.Position-parsed.Start:parsed.Map.ToOutput(request.Position)??0;
        (int line,int column)? Back(Location location){if(parsed.Map is null||location.SourceTree!=tree)return null;var source=parsed.Map.ToSource(location.SourceSpan.Start-prefix.Length);if(source is null)return null;var before=request.Text[..source.Value];return (before.Count(c=>c==(char)10),source.Value-before.LastIndexOf((char)10)-1);}
        var position=Math.Clamp(prefix.Length+member,prefix.Length,Math.Min(prefix.Length+parsed.Members.Length,syntax.FullSpan.End-1));
        var token=syntax.FindToken(Math.Max(0,position-1));
        var diagnostics=compilation.GetDiagnostics().Where(d=>d.Location.SourceTree==tree&&d.Severity==DiagnosticSeverity.Error).Select(d=>{var location=d.Location.GetMappedLineSpan();var back=Back(d.Location);return new{line=back?.line??location.StartLinePosition.Line,column=back?.column??location.StartLinePosition.Character,length=Math.Max(1,d.Location.SourceSpan.Length),message=d.GetMessage()};}).ToArray();
        ITypeSymbol? container=null;
        var access=token.Parent?.AncestorsAndSelf().OfType<MemberAccessExpressionSyntax>().FirstOrDefault();
        if(access is not null)container=model.GetTypeInfo(access.Expression).Type;
        var symbols=container is not null?container.GetMembers().Where(s=>s.DeclaredAccessibility==Accessibility.Public):model.LookupSymbols(position);
        var completions=symbols.Where(s=>!s.IsImplicitlyDeclared&&s.CanBeReferencedByName).GroupBy(s=>s.Name).Take(500).Select(g=>new{label=g.Key,detail=g.First().ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat),kind=g.First().Kind.ToString()}).ToArray();
        ISymbol? symbol=null;
        foreach(var node in token.Parent?.AncestorsAndSelf()??Enumerable.Empty<SyntaxNode>())
        {symbol=model.GetSymbolInfo(node).Symbol??model.GetDeclaredSymbol(node);if(symbol is not null)break;}
        object Location(Location location){var mapped=location.GetMappedLineSpan();var back=Back(location);return new{file=mapped.Path,line=back?.line??mapped.StartLinePosition.Line,column=back?.column??mapped.StartLinePosition.Character,length=Math.Max(1,location.SourceSpan.Length)};}
        var definitions=symbol?.Locations.Where(l=>l.IsInSource).Select(Location).ToArray()??Array.Empty<object>();
        if(site is not null)
        {
            // Names in a header resolve against the members the declarations generate.
            string? code=null;ISymbol? target=null;
            var page=syntax.DescendantNodes().OfType<ClassDeclarationSyntax>().First(c=>c.Identifier.ValueText=="EditorPage");
            if(site.Owner=="inject"&&site.Word.Length>0)
            {
                var parts=site.Header.Split(' ',StringSplitOptions.RemoveEmptyEntries);
                var property=parts.Length==2?page.Members.OfType<PropertyDeclarationSyntax>().FirstOrDefault(p=>p.Identifier.ValueText==parts[1]):null;
                if(property is not null&&model.GetTypeInfo(property.Type).Type is {TypeKind:not TypeKind.Error} type){code=type.ToDisplayString()+" "+parts[1];target=type;}
            }
            if(site.Owner=="action"&&site.Word.Length>0)
            {
                var name=System.Text.RegularExpressions.Regex.Match(site.Header,@"^\s*([A-Za-z_]\w*)").Groups[1].Value;
                var method=name.Length==0?null:page.Members.OfType<MethodDeclarationSyntax>().FirstOrDefault(m=>m.Identifier.ValueText==char.ToUpperInvariant(name[0])+name[1..]);
                var parameter=method?.ParameterList.Parameters.FirstOrDefault(p=>p.Identifier.ValueText==site.Word);
                var named=System.Text.RegularExpressions.Regex.IsMatch(site.Before,@"[(,]\s*(\[[^\]]*\]\s*)*$");
                if(parameter is not null&&named)code=parameter.ToString();
                else if(method is not null&&site.Word==name&&site.Before.Trim().Length==0)code=name+"("+string.Join(", ",method.ParameterList.Parameters.Select(p=>p.ToString()))+")";
            }
            var targets=target?.Locations.Where(l=>l.IsInSource&&l.SourceTree!=tree).Select(Location).ToArray()??Array.Empty<object>();
            return new{serverEnd=int.MaxValue,frontend,diagnostics,completions=Array.Empty<object>(),definitions=targets,hover=code,note=ShardDeclarations.Note(site),edits=Array.Empty<object>()};
        }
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
        return new{serverEnd=parsed.End,frontend,diagnostics,completions,definitions,hover=symbol?.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat),edits};
    }
}
