using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Shard.Compiler;

/// <summary>A span copied verbatim from the .shard source (Source) into generated text (Output).</summary>
public sealed record Segment(int Source,int Output,int Length);

public sealed class SourceMap(IReadOnlyList<Segment> segments)
{
    public IReadOnlyList<Segment> Segments{get;}=segments;
    public int? ToOutput(int source){foreach(var s in Segments)if(source>=s.Source&&source<=s.Source+s.Length)return s.Output+source-s.Source;return null;}
    public int? ToSource(int output){foreach(var s in Segments)if(output>=s.Output&&output<=s.Output+s.Length)return s.Source+output-s.Output;return null;}
}

/// <summary>
/// Shard's own declarations (@page, @use, @inject, @load, @action) rewritten into the classic
/// "@{ ... }" block. Every line keeps its number, so build errors keep their line; code written by the
/// user (bodies, expressions, @{ } blocks) is copied verbatim and recorded in the map, which the editor
/// uses for positions and the generator for exact columns (enhanced #line).
/// </summary>
public static class ShardSyntax
{
    static readonly string[] Directives=["@page","@use","@inject","@load","@action"];
    // Shard declarations, or a page that is markup only (no server code at all).
    public static bool Applies(string source){var i=Skip(source,0);return i<source.Length&&source[i]=='<'||Directives.Any(d=>At(source,i,d));}
    static bool At(string s,int i,string word)=>s.AsSpan(i).StartsWith(word)&&(i+word.Length>=s.Length||!(char.IsLetterOrDigit(s[i+word.Length])||s[i+word.Length]=='_'));
    internal static int Skip(string s,int i){while(i<s.Length&&(char.IsWhiteSpace(s[i])||s[i]=='\uFEFF'))i++;return i;}
    static ArgumentException Error(string source,int at,string message)=>new("line "+(source[..Math.Min(at,source.Length)].Count(c=>c=='\n')+1)+": "+message);
    /// <summary>Splits a declaration error into its 1-based line and message; other messages report line 1.</summary>
    public static (int Line,string Message) Located(string message)
    {
        var match=Regex.Match(message,@"^line (\d+): (.*)$",RegexOptions.Singleline);
        return match.Success?(int.Parse(match.Groups[1].Value),match.Groups[2].Value):(1,message);
    }

    public static (string Text,int ServerEnd,List<Segment> Map) Desugar(string source)
    {
        var output=new StringBuilder();var map=new List<Segment>();var members=false;
        void Copy(int from,int to){if(to>from)map.Add(new(from,output.Length,to-from));output.Append(source,from,to-from);}
        void Lines(int from,int to){for(var i=from;i<to;i++)if(source[i]=='\n')output.Append('\n');}
        var position=Skip(source,0);output.Append(source,0,position).Append("@{");
        while(true)
        {
            var next=Skip(source,position);output.Append(source,position,next-position);position=next;
            if(position>=source.Length||source[position]=='<')break;
            var lineEnd=source.IndexOf('\n',position);if(lineEnd<0)lineEnd=source.Length;
            var line=source[position..lineEnd].TrimEnd('\r');
            if(line.StartsWith("//",StringComparison.Ordinal)){output.Append(line);position+=line.Length;continue;}
            if(source.AsSpan(position).StartsWith("@{"))
            {
                var end=CloseBrace(source,position+1);
                output.Append("  ");Copy(position+2,end-1);output.Append(' ');position=end;members=true;continue;
            }
            if(At(source,position,"@page")||At(source,position,"@use"))
            {
                if(members)throw Error(source,position,"@page and @use come before @inject, @load, @action and @{ }.");
                output.Append(At(source,position,"@use")?"using "+line[4..].Trim()+";":"@attribute ["+PageClauses(source,position,line[5..])+"]");
                position=position+line.Length;continue;
            }
            members=true;
            if(At(source,position,"@inject"))
            {
                var parts=line[7..].Trim().Split(' ',StringSplitOptions.RemoveEmptyEntries);
                if(parts.Length!=2)throw Error(source,position,"@inject expects: @inject Type name");
                output.Append("[global::Shard.AspNetCore.Inject] private "+parts[0]+" "+parts[1]+" => Service<"+parts[0]+">();");
                position=position+line.Length;continue;
            }
            if(At(source,position,"@load"))
            {
                var bodyAt=position+5;
                while(bodyAt<source.Length&&source[bodyAt]!='{'&&!(source[bodyAt]=='='&&bodyAt+1<source.Length&&source[bodyAt+1]=='>'))bodyAt++;
                var attributes=Access(source,position,source[(position+5)..bodyAt],"load").ToArray();
                output.Append((attributes.Length>0?"["+string.Join(", ",attributes)+"] ":"")+"public async global::System.Threading.Tasks.Task<Data> Load()");Lines(position,bodyAt);
                position=Body(source,bodyAt,output,Copy,false);continue;
            }
            if(At(source,position,"@action"))
            {
                var nameAt=Skip(source,position+7);var nameEnd=nameAt;
                while(nameEnd<source.Length&&(char.IsLetterOrDigit(source[nameEnd])||source[nameEnd]=='_'))nameEnd++;
                var open=Skip(source,nameEnd);
                if(nameEnd==nameAt||open>=source.Length||source[open]!='(')throw Error(source,position,"@action expects: @action name(input) access { ... }");
                var close=CloseHeader(source,open);var name=source[nameAt..nameEnd];
                var parameters=SplitTop(source[(open+1)..(close-1)]).Where(p=>p.Trim().Length>0).Select(p=>Parameter(source,position,p)).ToArray();
                var bodyAt=close;
                while(bodyAt<source.Length&&source[bodyAt]!='{'&&!(source[bodyAt]=='='&&bodyAt+1<source.Length&&source[bodyAt+1]=='>'))bodyAt++;
                var attributes=new List<string>{"global::Shard.AspNetCore.Action"};attributes.AddRange(Access(source,position,source[close..bodyAt],"action"));
                output.Append("["+string.Join(", ",attributes)+"] public async global::System.Threading.Tasks.Task<global::Shard.AspNetCore.ShardResult> "+char.ToUpperInvariant(name[0])+name[1..]+"("+string.Join(", ",parameters)+")");
                Lines(position,bodyAt);
                position=Body(source,bodyAt,output,Copy,true);continue;
            }
            throw Error(source,position,"Expected @page, @use, @inject, @load, @action, @{ or markup.");
        }
        // Close the block on the last server line so the markup keeps its line numbers.
        var at=output.Length;while(at>0&&char.IsWhiteSpace(output[at-1]))at--;
        output.Insert(at,'}');foreach(var s in map.ToArray())if(s.Output>=at){map.Remove(s);map.Add(s with{Output=s.Output+1});}
        return (output.ToString(),position,map);
    }

    static int Body(string source,int at,StringBuilder output,Action<int,int> copy,bool action)
    {
        if(at<source.Length&&source[at]=='{')
        {
            var end=CloseBrace(source,at);output.Append('{');copy(at+1,end-1);
            // An action body that ends without return refreshes the page.
            output.Append(action?" return Refresh(); }":"}");return end;
        }
        if(at+1<source.Length&&source[at]=='='&&source[at+1]=='>')
        {
            var start=at+2;var end=ExpressionEnd(source,start);output.Append("=>");copy(start,end);output.Append(';');
            if(end<source.Length&&source[end]==';')end++;
            return end;
        }
        throw Error(source,at,"Expected { or => after the declaration.");
    }

    internal static int CloseBrace(string source,int open)
    {
        var depth=0;
        foreach(var token in SyntaxFactory.ParseTokens(source[open..]))
        {
            if(token.IsKind(SyntaxKind.OpenBraceToken))depth++;
            if(token.IsKind(SyntaxKind.CloseBraceToken)&&--depth==0)return open+token.Span.End;
            if(token.IsKind(SyntaxKind.EndOfFileToken))break;
        }
        throw Error(source,open,"Block is not closed.");
    }

    // An expression body ends before the next line that starts a directive or markup, or at ";".
    internal static int ExpressionEnd(string source,int start)
    {
        int depth=0,last=start;var newline=false;
        foreach(var token in SyntaxFactory.ParseTokens(source[start..]))
        {
            if(token.IsKind(SyntaxKind.EndOfFileToken))break;
            var lineStart=newline||token.LeadingTrivia.Any(t=>t.IsKind(SyntaxKind.EndOfLineTrivia));
            if(depth==0&&lineStart&&(token.Text.StartsWith('@')||token.IsKind(SyntaxKind.LessThanToken)))break;
            if(depth==0&&token.IsKind(SyntaxKind.SemicolonToken))break;
            if(token.Kind() is SyntaxKind.OpenParenToken or SyntaxKind.OpenBraceToken or SyntaxKind.OpenBracketToken)depth++;
            if(token.Kind() is SyntaxKind.CloseParenToken or SyntaxKind.CloseBraceToken or SyntaxKind.CloseBracketToken)depth--;
            last=start+token.Span.End;newline=token.TrailingTrivia.Any(t=>t.IsKind(SyntaxKind.EndOfLineTrivia));
        }
        return last;
    }

    // Header scanning knows Shard's own literals: "strings" and the /regex/ after "matches".
    static int Literal(string s,int i)
    {
        if(s[i]=='"'){for(var j=i+1;j<s.Length;j++){if(s[j]=='\\'){j++;continue;}if(s[j]=='"')return j;}}
        if(s[i]=='/'&&Regex.IsMatch(s[..i],@"matches\s*$")){for(var j=i+1;j<s.Length;j++){if(s[j]=='\\'){j++;continue;}if(s[j]=='/')return j;}}
        return i;
    }
    internal static int CloseHeader(string s,int open)
    {
        var depth=0;
        for(var i=open;i<s.Length;i++)
        {
            i=Literal(s,i);
            if(s[i] is '(' or '[')depth++;
            else if(s[i] is ')' or ']'&&--depth==0)return i+1;
        }
        throw Error(s,open,"Input list is not closed.");
    }
    internal static List<string> SplitTop(string s)
    {
        var parts=new List<string>();int depth=0,from=0;
        for(var i=0;i<s.Length;i++)
        {
            i=Literal(s,i);
            if(s[i] is '(' or '[')depth++;else if(s[i] is ')' or ']')depth--;
            else if(s[i]==','&&depth==0){parts.Add(s[from..i]);from=i+1;}
        }
        parts.Add(s[from..]);return parts;
    }

    static readonly Regex Named=new(@"^(?<name>[A-Za-z_]\w*)(?<optional>\?)?\s*:\s*(?<type>.+)$",RegexOptions.Singleline);
    static readonly Regex Typed=new(@"^(?<base>[A-Za-z_][\w.]*(?:<[^()]*>)?)(?<nullable>\?)?\s*(?:\((?<min>-?[\d.]*)\s*\.\.\s*(?<max>-?[\d.]*)\))?\s*(?:matches\s*/(?<re>.*)/)?$",RegexOptions.Singleline);
    static readonly Regex Union=new("^\"(?:[^\"\\\\]|\\\\.)*\"(?:\\s*\\|\\s*\"(?:[^\"\\\\]|\\\\.)*\")*$");

    static string Parameter(string source,int at,string text)
    {
        var p=text.Trim();var attributes=new StringBuilder();
        while(p.StartsWith('[')){var end=CloseHeader(p,0);attributes.Append(p[..end]).Append(' ');p=p[end..].Trim();}
        var named=Named.Match(p);if(!named.Success)throw Error(source,at,"Write input as name: type (\""+p+"\").");
        var name=named.Groups["name"].Value;var optional=named.Groups["optional"].Success;var type=named.Groups["type"].Value.Trim();
        var checks=new List<string>();string cs;
        if(type.StartsWith('"'))
        {
            if(!Union.IsMatch(type))throw Error(source,at,"A choice is written as \"a\" | \"b\" (\""+type+"\").");
            cs="string";checks.Add("AllowedValues("+string.Join(", ",Regex.Matches(type,"\"(?:[^\"\\\\]|\\\\.)*\"").Select(m=>m.Value))+")");
        }
        else
        {
            var typed=Typed.Match(type);if(!typed.Success)throw Error(source,at,"Unsupported input type \""+type+"\".");
            cs=typed.Groups["base"].Value;optional|=typed.Groups["nullable"].Success;
            if(typed.Groups["min"].Success||typed.Groups["max"].Success)
            {
                string min=typed.Groups["min"].Value,max=typed.Groups["max"].Value;
                if(cs=="string")checks.Add(max.Length>0?"StringLength("+max+(min.Length>0?", MinimumLength = "+min:"")+")":"MinLength("+min+")");
                else if(cs is "int" or "double")checks.Add("Range("+(min.Length>0?min:cs+".MinValue")+", "+(max.Length>0?max:cs+".MaxValue")+")");
                else throw Error(source,at,"A range applies to string, int or double (\""+name+"\").");
            }
            if(typed.Groups["re"].Success)checks.Add("RegularExpression(@\""+typed.Groups["re"].Value.Replace("\"","\"\"")+"\")");
        }
        if(!optional&&cs=="string")checks.Insert(0,"Required");
        return attributes+(checks.Count>0?"["+string.Join(", ",checks)+"] ":"")+cs+(optional?"?":"")+" "+name;
    }

    // Clauses after @page, @load or @action: anyone, requires <Policy>; dev (page); render server|prerender (load).
    static IEnumerable<string> Access(string source,int at,string clauses,string owner)
    {
        var words=clauses.Split((char[])[' ','\t','\r','\n'],StringSplitOptions.RemoveEmptyEntries);
        for(var i=0;i<words.Length;i++)
        {
            if(words[i]=="anyone"){if(owner=="page")throw Error(source,at,"@page anyone is not supported; mark @load and each @action explicitly.");yield return "AllowAnonymous";}
            else if(owner=="page"&&words[i]=="dev")yield return "global::Shard.AspNetCore.DevelopmentOnly";
            else if(words[i]=="requires"&&i+1<words.Length&&Regex.IsMatch(words[i+1],@"^[A-Za-z_][\w.]*$"))yield return "Authorize(Policy = \""+words[++i]+"\")";
            else if(owner=="load"&&words[i]=="render"&&i+1<words.Length&&words[i+1] is "server" or "prerender")yield return "Render(RenderMode."+(words[++i]=="server"?"Server":"Prerender")+")";
            else throw Error(source,at,"Unknown clause \""+words[i]+"\"; use anyone or requires <Policy>"+(owner=="page"?" or dev":owner=="load"?" or render server|prerender":"")+".");
        }
    }
    static string PageClauses(string source,int at,string clauses)
    {
        var list=Access(source,at,clauses,"page").ToArray();
        if(list.Length==0)throw Error(source,at,"@page expects dev and/or requires <Policy>.");
        return string.Join(", ",list);
    }
}
