using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;

namespace Shard.Compiler;

/// <summary>
/// Formats the server part of a .shard page: declaration headers by Shard's own rules, C# bodies with the
/// Roslyn formatter. The markup is returned untouched (the editor formats it with Prettier) and starts at
/// MarkupStart in the new text. A page that does not parse, or a result that would not compile to the same
/// tokens and comments, gives null: formatting never changes what a page means.
/// </summary>
public static class ShardFormat
{
    public sealed record Result(string Text,int MarkupStart);
    static readonly Lazy<AdhocWorkspace> Workspace=new(()=>new AdhocWorkspace());
    static readonly Regex Named=new(@"^(?<name>[A-Za-z_]\w*)(?<optional>\?)?\s*:\s*(?<type>.+)$",RegexOptions.Singleline);
    static readonly Regex Union=new("^\"(?:[^\"\\\\]|\\\\.)*\"(?:\\s*\\|\\s*\"(?:[^\"\\\\]|\\\\.)*\")*$");
    static readonly Regex Using=new(@"^\s*using\s[^;{}]+;[ \t]*$");

    public static Result? Format(string source)
    {
        ServerSource before;try{before=Parser.Split(source);}catch(ArgumentException){return null;}
        var crlf=source.Contains("\r\n");var text=source.Replace("\r\n","\n");
        var bom=text.StartsWith('﻿')?"﻿":"";
        string server;int markupAt;
        try{(server,markupAt)=Server(text,bom.Length);}catch(ArgumentException){return null;}
        var markup=text[markupAt..];
        var result=bom+server+(server.Length==0?"":markup.Length==0?"\n":"\n\n");
        var markupStart=result.Length;result+=markup;
        if(crlf){markupStart+=result[..markupStart].Count(c=>c=='\n');result=result.Replace("\n","\r\n");}
        try{if(Signature(Parser.Split(result))!=Signature(before))return null;}catch(ArgumentException){return null;}
        return new(result,markupStart);
    }

    // What a page compiles to: tokens and comments of the server part, page usings and attributes.
    static string Signature(ServerSource s)
    {
        var parts=new List<string>(s.Usings.Select(u=>string.Concat(u.Where(c=>!char.IsWhiteSpace(c)))));
        parts.AddRange(s.Attributes.Select(a=>string.Concat(a.Text.Where(c=>!char.IsWhiteSpace(c)))));
        foreach(var token in SyntaxFactory.ParseTokens(s.Members))
        {
            foreach(var trivia in token.LeadingTrivia.Concat(token.TrailingTrivia))
                if(trivia.Kind() is SyntaxKind.SingleLineCommentTrivia or SyntaxKind.MultiLineCommentTrivia)parts.Add(Regex.Replace(trivia.ToString(),@"\s+"," ").Trim());
            parts.Add(token.Text);
        }
        return string.Join("\u0001",parts);
    }

    static (string Text,int MarkupAt) Server(string s,int start)
    {
        var items=new List<string>();var position=ShardSyntax.Skip(s,start);var block=false;
        while(true)
        {
            var next=ShardSyntax.Skip(s,position);
            var blank=s[position..next].Count(c=>c=='\n')>=2;position=next;
            if(position>=s.Length||s[position]=='<')break;
            var lineEnd=s.IndexOf('\n',position);if(lineEnd<0)lineEnd=s.Length;
            var line=s[position..lineEnd];
            string item;var isBlock=true;
            if(line.StartsWith("//",StringComparison.Ordinal)){item=line.TrimEnd();position=lineEnd;isBlock=false;}
            else if(s.AsSpan(position).StartsWith("@{"))
            {
                var end=ShardSyntax.CloseBrace(s,position+1);var members=Members(s[(position+2)..(end-1)]);
                item=members.Length==0?"@{\n}":"@{\n"+members+"\n}";position=end;
            }
            else if(Word(s,position) is "@page" or "@use" or "@inject")
            {
                item=string.Join(' ',line.Split((char[])[' ','\t'],StringSplitOptions.RemoveEmptyEntries));position=lineEnd;isBlock=false;
            }
            else if(Word(s,position)=="@load")
            {
                var bodyAt=BodyAt(s,position+5);
                item="@load"+Clauses(s[(position+5)..bodyAt]);(item,position)=Body(s,bodyAt,item,true);
            }
            else if(Word(s,position)=="@action")
            {
                var nameAt=ShardSyntax.Skip(s,position+7);var nameEnd=nameAt;
                while(nameEnd<s.Length&&(char.IsLetterOrDigit(s[nameEnd])||s[nameEnd]=='_'))nameEnd++;
                var open=ShardSyntax.Skip(s,nameEnd);
                if(nameEnd==nameAt||open>=s.Length||s[open]!='(')throw new ArgumentException("Not an action.");
                var close=ShardSyntax.CloseHeader(s,open);
                var inputs=ShardSyntax.SplitTop(s[(open+1)..(close-1)]).Where(p=>p.Trim().Length>0).Select(Input);
                var bodyAt=BodyAt(s,close);
                item="@action "+s[nameAt..nameEnd]+"("+string.Join(", ",inputs)+")"+Clauses(s[close..bodyAt]);
                (item,position)=Body(s,bodyAt,item,true);
            }
            else throw new ArgumentException("Unknown declaration.");
            // One blank line around blocks; between one-line declarations the author's blank lines stay (at most one).
            if(items.Count>0&&(blank||block||isBlock))items.Add("");
            items.Add(item);block=isBlock;
        }
        return (string.Join('\n',items),position);
    }

    static string Word(string s,int at){var end=at+1;while(end<s.Length&&(char.IsLetterOrDigit(s[end])||s[end]=='_'))end++;return s[at..end];}
    static int BodyAt(string s,int at){while(at<s.Length&&s[at]!='{'&&!(s[at]=='='&&at+1<s.Length&&s[at+1]=='>'))at++;return at;}
    static string Clauses(string text){var words=text.Split((char[])[' ','\t','\r','\n'],StringSplitOptions.RemoveEmptyEntries);return words.Length==0?"":" "+string.Join(' ',words);}

    static string Input(string text)
    {
        var p=text.Trim();var attributes=new StringBuilder();
        while(p.StartsWith('[')){var end=ShardSyntax.CloseHeader(p,0);attributes.Append(p[..end]).Append(' ');p=p[end..].Trim();}
        var named=Named.Match(p);if(!named.Success)return attributes+p;
        var type=named.Groups["type"].Value.Trim();
        if(Union.IsMatch(type))type=string.Join(" | ",Regex.Matches(type,"\"(?:[^\"\\\\]|\\\\.)*\"").Select(m=>m.Value));
        return attributes+named.Groups["name"].Value+(named.Groups["optional"].Success?"?":"")+": "+type;
    }

    static (string Text,int End) Body(string s,int at,string header,bool _)
    {
        if(at<s.Length&&s[at]=='{')
        {
            var end=ShardSyntax.CloseBrace(s,at);var body=Statements(s[(at+1)..(end-1)]);
            return (body.Length==0?header+" { }":header+" {\n"+body+"\n}",end);
        }
        if(at+1<s.Length&&s[at]=='='&&s[at+1]=='>')
        {
            var end=ShardSyntax.ExpressionEnd(s,at+2);var expression=Expression(s[(at+2)..end]);
            var semicolon=end<s.Length&&s[end]==';';
            return (header+" => "+expression+(semicolon?";":""),semicolon?end+1:end);
        }
        throw new ArgumentException("No body.");
    }

    static SyntaxNode Formatted(string code)=>Formatter.Format(CSharpSyntaxTree.ParseText(code).GetRoot(),Workspace.Value);

    // Statements of a body, at one indent (four spaces).
    static string Statements(string code)
    {
        if(code.Trim().Length==0)return "";
        var body=Formatted("class __S{async void __M(){\n"+code+"\n}}").DescendantNodes().OfType<MethodDeclarationSyntax>().First().Body!;
        var from=body.OpenBraceToken.Span.End;var to=body.CloseBraceToken.SpanStart;
        return Lines(body.SyntaxTree.GetText().ToString(new Microsoft.CodeAnalysis.Text.TextSpan(from,to-from)),4,Inside(body,from));
    }

    // Members of an @{ } block, at one indent; usings stay first.
    static string Members(string code)
    {
        var lines=code.Replace("\r\n","\n").Split('\n').ToList();var usings=new List<string>();
        while(lines.Count>0&&(lines[0].Trim().Length==0||Using.IsMatch(lines[0]))){if(lines[0].Trim().Length>0)usings.Add("    "+lines[0].Trim());lines.RemoveAt(0);}
        var rest=string.Join('\n',lines);var members="";
        if(rest.Trim().Length>0)
        {
            var type=Formatted("class __S{\n"+rest+"\n}").DescendantNodes().OfType<ClassDeclarationSyntax>().First();
            var inner=type.ToFullString();inner=inner[(type.OpenBraceToken.Span.End-type.FullSpan.Start)..(type.CloseBraceToken.SpanStart-type.FullSpan.Start)];
            members=Lines(inner,0);
        }
        return string.Join('\n',usings)+(usings.Count>0&&members.Length>0?"\n\n":"")+members;
    }

    static string Expression(string code)
    {
        var method=Formatted("class __S{object __M()=>"+code.Trim()+";}").DescendantNodes().OfType<MethodDeclarationSyntax>().First();
        var expression=method.ExpressionBody!.Expression;
        return Lines(expression.ToString(),4,Inside(expression,expression.SpanStart)).Trim();
    }

    // Lines (counted from `from`) that begin inside a multi-line string: their text is the string's value.
    static HashSet<int> Inside(SyntaxNode node,int from)
    {
        var text=node.SyntaxTree.GetText();var first=text.Lines.GetLineFromPosition(from).LineNumber;var lines=new HashSet<int>();
        foreach(var token in node.DescendantTokens().Where(t=>t.Text.Contains('\n')))
            for(var l=text.Lines.GetLineFromPosition(token.SpanStart).LineNumber+1;l<=text.Lines.GetLineFromPosition(token.Span.End).LineNumber;l++)lines.Add(l-first);
        return lines;
    }

    // Removes `dedent` leading spaces and trailing spaces (not inside multi-line strings), then blank edge lines.
    static string Lines(string text,int dedent,HashSet<int>? keep=null)
    {
        var lines=text.Replace("\r\n","\n").Split('\n').Select((l,i)=>keep?.Contains(i)==true?l:l.TrimEnd()).ToList();
        var pad=new string(' ',Math.Max(dedent,0));
        for(var i=0;i<lines.Count;i++)if(dedent>0&&keep?.Contains(i)!=true&&lines[i].StartsWith(pad))lines[i]=lines[i][dedent..];
        while(lines.Count>0&&lines[0].Length==0)lines.RemoveAt(0);
        while(lines.Count>0&&lines[^1].Length==0)lines.RemoveAt(lines.Count-1);
        return string.Join('\n',lines);
    }
}
