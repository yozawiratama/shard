using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Shard.Compiler;
public sealed record PageAttribute(string Text,int Line);
public sealed record ServerSource(int Start,int End,string Members,string[] Usings,string Frontend,PageAttribute[] Attributes,SourceMap? Map=null);
public static class Parser
{
    // One list for build and editor: a page compiles the same way in both.
    public static readonly string[] DefaultUsings=["System","System.Collections.Generic","System.Linq","System.Threading","System.Threading.Tasks","System.ComponentModel.DataAnnotations","System.Security.Claims","Microsoft.AspNetCore.Authentication","Microsoft.AspNetCore.Authorization","Microsoft.AspNetCore.Hosting","Microsoft.AspNetCore.Http","Microsoft.AspNetCore.Mvc","Microsoft.Extensions.Hosting","Shard.AspNetCore"];
    public static string UsingPrelude(string[] pageUsings)
    {
        var written=pageUsings.Select(u=>string.Concat(u.Where(c=>!char.IsWhiteSpace(c)))).ToHashSet(StringComparer.Ordinal);
        return string.Concat(DefaultUsings.Where(n=>!written.Contains("using"+n+";")).Select(n=>"using "+n+";"));
    }
    public static string AttributeLines(PageAttribute[] attributes,string file)=>string.Concat(attributes.Select(a=>"#line "+a.Line+" \""+file.Replace('\\','/')+"\"\n"+a.Text+"\n#line default\n"));
    // Page-level attributes: "@attribute [..]" lines at the top of the block, before any member.
    static string Header(string source,int blockStart,string block,List<PageAttribute> attributes)
    {
        var chars=block.ToCharArray();var position=0;
        while(position<block.Length)
        {
            var end=block.IndexOf('\n',position);if(end<0)end=block.Length;
            var line=block[position..end].Trim();
            if(line.StartsWith("@attribute",StringComparison.Ordinal)&&(line.Length==10||char.IsWhiteSpace(line[10])||line[10]=='['))
            {
                var text=line[10..].Trim();
                if(!text.StartsWith('[')||!text.EndsWith(']'))throw new ArgumentException("@attribute expects one [Attribute] list on a single line.");
                attributes.Add(new(text,source[..(blockStart+position)].Count(c=>c=='\n')+1));
                for(var i=position;i<end;i++)if(chars[i]!='\r')chars[i]=' ';
            }
            else if(line.Length!=0&&!line.StartsWith("//",StringComparison.Ordinal)&&!(line.StartsWith("using ",StringComparison.Ordinal)&&line.EndsWith(';')))break;
            position=end+1;
        }
        return new string(chars);
    }
    public static ServerSource Split(string source)
    {
        if(!ShardSyntax.Applies(source))return Classic(source);
        // Shard declarations become a classic block; the markup keeps its original offsets.
        var (text,serverEnd,map)=ShardSyntax.Desugar(source);var inner=Classic(text);
        var frontend=source.ToCharArray();for(var i=0;i<serverEnd;i++)if(frontend[i]!='\n'&&frontend[i]!='\r')frontend[i]=' ';
        return inner with{End=serverEnd,Frontend=new string(frontend),Map=new SourceMap(map.Select(m=>m with{Output=m.Output-inner.Start}).ToArray())};
    }
    static ServerSource Classic(string source)
    {
        var start=0;while(start<source.Length&&(char.IsWhiteSpace(source[start])||source[start]=='\uFEFF'))start++;
        if(!source.AsSpan(start).StartsWith("@{"))throw new ArgumentException("Expected leading @{ server block.");
        int depth=0,end=-1;
        foreach(var token in SyntaxFactory.ParseTokens(source[(start+1)..]))
        {
            if(token.IsKind(SyntaxKind.OpenBraceToken))depth++;
            if(token.IsKind(SyntaxKind.CloseBraceToken)&&--depth==0){end=start+1+token.Span.End;break;}
        }
        if(end<0)throw new ArgumentException("Server block is not closed.");
        var attributes=new List<PageAttribute>();var block=Header(source,start+2,source[(start+2)..(end-1)],attributes);
        var root=SyntaxFactory.ParseCompilationUnit(block);
        var members=block.ToCharArray();
        foreach(var directive in root.Usings)
            for(var i=directive.Span.Start;i<directive.Span.End;i++)if(members[i]!='\n'&&members[i]!='\r')members[i]=' ';
        var frontend=source.ToCharArray();for(var i=0;i<end;i++)if(frontend[i]!='\n'&&frontend[i]!='\r')frontend[i]=' ';
        return new(start+2,end,new string(members),root.Usings.Select(u=>u.ToString()).ToArray(),new string(frontend),attributes.ToArray());
    }
    public static ClassDeclarationSyntax Class(string members)=>CSharpSyntaxTree.ParseText("class Page {\n"+members+"\n}").GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>().First();
    // "shard:page" is the page's own module; the editor sees the route-keyed module it stands for.
    public static string ResolveSelfImport(string frontend,string key)=>System.Text.RegularExpressions.Regex.Replace(frontend,"(['\"])shard:page\\1",m=>m.Groups[1].Value+"shard:pages/"+key+m.Groups[1].Value);
}
