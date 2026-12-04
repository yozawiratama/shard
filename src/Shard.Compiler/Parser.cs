using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Shard.Compiler;
public sealed record ServerSource(int Start,int End,string Members,string[] Usings,string Frontend);
public static class Parser
{
    public static ServerSource Split(string source)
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
        var block=source[(start+2)..(end-1)];
        var root=SyntaxFactory.ParseCompilationUnit(block);
        var members=block.ToCharArray();
        foreach(var directive in root.Usings)
            for(var i=directive.Span.Start;i<directive.Span.End;i++)if(members[i]!='\n'&&members[i]!='\r')members[i]=' ';
        var frontend=source.ToCharArray();for(var i=0;i<end;i++)if(frontend[i]!='\n'&&frontend[i]!='\r')frontend[i]=' ';
        return new(start+2,end,new string(members),root.Usings.Select(u=>u.ToString()).ToArray(),new string(frontend));
    }
    public static ClassDeclarationSyntax Class(string members)=>CSharpSyntaxTree.ParseText("class Page {\n"+members+"\n}").GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>().First();
}
