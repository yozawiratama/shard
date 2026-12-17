using System.Text.RegularExpressions;

namespace Shard.Compiler;

/// <summary>
/// Where the editor cursor sits inside a declaration header. Directive is true on the "@word" itself;
/// otherwise Owner names the directive (page, use, inject, load, action), Header is the text after it,
/// Before is the header text up to the word under the cursor.
/// </summary>
public sealed record DeclarationSite(string Owner,bool Directive,int WordStart,int WordLength,string Word,string Before,string Header);

/// <summary>
/// Editor support for Shard declarations. It reads the text only and tolerates unfinished input, because
/// completion is asked for while a declaration is still being typed and the page does not parse yet.
/// C# bodies, @{ } blocks and markup are not declarations: Find returns null there.
/// </summary>
public static class ShardDeclarations
{
    static readonly (string Name,string Snippet,string Note)[] Directives=
    [
        ("@page","@page requires ${1:Policy}","Applies to the whole page. `@page requires Policy` asks for an authorization policy; `@page dev` serves the page in Development only."),
        ("@use","@use ${1:Namespace}","Imports a C# namespace for the server part: `@use My.Namespace`."),
        ("@inject","@inject ${1:Type} ${2:name}","Takes a service from dependency injection: `@inject Type name`."),
        ("@load","@load => new Data($0)","Loads the page on the server and returns its `Data` record. Access: `anyone` or `requires Policy`. Rendering: `render server` or `render prerender`."),
        ("@action","@action ${1:name}(${2}) {\n\t$0\n}","A server action the page can call: `@action name(input) access { ... }`. Access is `anyone` or `requires Policy`. A body that ends without `return` refreshes the page.")
    ];
    static readonly Dictionary<string,string> Words=new()
    {
        ["anyone"]="Open to callers who are not signed in.",
        ["requires"]="Asks for the named authorization policy: `requires Policy`.",
        ["dev"]="Served in the Development environment only.",
        ["render"]="Chooses how the page is rendered: `render server` or `render prerender`.",
        ["server"]="`render server`: the page is rendered on the server for each request.",
        ["prerender"]="`render prerender`: the page is rendered ahead of time.",
        ["matches"]="The value must match the regular expression: `matches /pattern/`."
    };
    static readonly (string Label,string Detail)[] Types=
    [
        ("string","text; string(..200) limits the length"),("int","whole number; int(1..) sets a range"),("double","number; double(0..1) sets a range"),
        ("bool","true or false"),("decimal","exact decimal number"),("long","large whole number"),("DateTime","date and time"),("Guid","unique identifier")
    ];

    public static DeclarationSite? Find(string source,int position)
    {
        if(position<0||position>source.Length)return null;
        try{return Scan(source,position);}catch(ArgumentException){return null;}
    }

    static DeclarationSite? Scan(string s,int position)
    {
        var at=0;
        while(true)
        {
            at=ShardSyntax.Skip(s,at);
            if(at>=s.Length||s[at]=='<'||position<at)return null;
            var lineEnd=s.IndexOf('\n',at);if(lineEnd<0)lineEnd=s.Length;
            if(lineEnd>at&&s[lineEnd-1]=='\r')lineEnd--;
            if(s.AsSpan(at).StartsWith("//")){at=lineEnd;continue;}
            if(s.AsSpan(at).StartsWith("@{")){at=ShardSyntax.CloseBrace(s,at+1);if(position<at)return null;continue;}
            if(s[at]!='@')return null;
            var wordEnd=at+1;while(wordEnd<s.Length&&char.IsLetter(s[wordEnd]))wordEnd++;
            var word=s[at..wordEnd];
            if(position<=wordEnd)return Directives.Any(d=>d.Name.StartsWith(word,StringComparison.Ordinal))?new("",true,at,wordEnd-at,word,"",""):null;
            if(!Directives.Any(d=>d.Name==word))return null;
            var owner=word[1..];int headerEnd,next;
            if(owner is "page" or "use" or "inject")headerEnd=next=lineEnd;
            else
            {
                var from=wordEnd;
                if(owner=="action")
                {
                    var open=s.IndexOf('(',wordEnd,lineEnd-wordEnd);
                    if(open>=0)
                    {
                        // An input list that is still open runs until the next declaration or the markup.
                        try{from=ShardSyntax.CloseHeader(s,open);}
                        catch(ArgumentException){var limit=Boundary(s,lineEnd);return position<=limit?Site(s,owner,wordEnd,limit,position):null;}
                    }
                }
                var body=from;
                while(body<s.Length&&s[body]!='{'&&s[body]!='\n'&&!(s[body]=='='&&body+1<s.Length&&s[body+1]=='>'))body++;
                if(body>=s.Length||s[body]=='\n'){headerEnd=body>from&&s[body-1]=='\r'?body-1:body;next=body;}
                else if(s[body]=='{'){headerEnd=body;next=ShardSyntax.CloseBrace(s,body);}
                else{headerEnd=body;next=ShardSyntax.ExpressionEnd(s,body+2);if(next<s.Length&&s[next]==';')next++;}
            }
            if(position<=headerEnd)return Site(s,owner,wordEnd,headerEnd,position);
            if(position<next)return null;
            at=Math.Max(next,headerEnd);
        }
    }

    static int Boundary(string s,int from)
    {
        for(var i=s.IndexOf('\n',Math.Min(from,s.Length));i>=0;i=s.IndexOf('\n',i+1))
        {
            var start=ShardSyntax.Skip(s,i);
            if(start<s.Length&&(s[start]=='@'||s[start]=='<'))return i>0&&s[i-1]=='\r'?i-1:i;
        }
        return s.Length;
    }

    static DeclarationSite Site(string s,string owner,int headerStart,int headerEnd,int position)
    {
        static bool Part(char c)=>char.IsLetterOrDigit(c)||c=='_';
        int start=position,end=position;
        while(start>headerStart&&Part(s[start-1]))start--;
        while(end<headerEnd&&Part(s[end]))end++;
        return new(owner,false,start,end-start,s[start..end],s[headerStart..start],s[headerStart..headerEnd]);
    }

    public static IEnumerable<(string Label,string Detail,string? Snippet)> Completions(DeclarationSite site)
    {
        if(site.Directive)return Directives.Select(d=>(d.Name,Plain(d.Note),(string?)d.Snippet));
        var previous=site.Before.Split((char[])[' ','\t','\r','\n'],StringSplitOptions.RemoveEmptyEntries).LastOrDefault()??"";
        string[] words=[];
        switch(site.Owner)
        {
            case "page":words=previous=="requires"?[]:["requires","dev"];break;
            case "load":words=previous=="requires"?[]:previous=="render"?["server","prerender"]:["anyone","requires","render"];break;
            case "action":
                var open=site.Before.IndexOf('(');
                if(open<0)break;
                bool closed;try{ShardSyntax.CloseHeader(site.Before,open);closed=true;}catch(ArgumentException){closed=false;}
                if(closed){words=previous=="requires"?[]:["anyone","requires"];break;}
                var input=ShardSyntax.SplitTop(site.Before[(open+1)..]).Last();var colon=input.IndexOf(':');
                if(colon<0)break;
                var type=input[(colon+1)..];
                if(type.Trim().Length==0)return Types.Select(t=>(t.Label,t.Detail,(string?)null));
                if(Regex.IsMatch(type,@"^\s*[A-Za-z_][\w.]*\??(\([^)]*\))?\s+$"))words=["matches"];
                break;
        }
        return words.Select(w=>(w,Plain(Words[w]),(string?)null));
    }

    /// <summary>Explanation for the directive or clause word under the cursor; null for anything else.</summary>
    public static string? Note(DeclarationSite site)
    {
        if(site.Directive)return Directives.Where(d=>d.Name==site.Word).Select(d=>d.Note).FirstOrDefault();
        // Inside the input list only "matches" is a Shard word; the rest are names and types.
        var open=site.Before.IndexOf('(');var inList=false;
        if(site.Owner=="action"&&open>=0){try{ShardSyntax.CloseHeader(site.Before,open);}catch(ArgumentException){inList=true;}}
        if(inList)return site.Word=="matches"?Words["matches"]:null;
        var allowed=site.Owner switch{"page"=>new[]{"requires","dev"},"load"=>["anyone","requires","render","server","prerender"],"action"=>["anyone","requires"],_=>[]};
        return allowed.Contains(site.Word)?Words[site.Word]:null;
    }

    static string Plain(string note)=>note.Replace("`","");

    /// <summary>
    /// Line ranges (zero-based, start..end) of the server part that can fold: each @action and @load from
    /// its header to the end of its body, and each @{ } block. Stops at the markup; unfinished text folds what it can.
    /// </summary>
    public static IEnumerable<(int Start,int End)> Folds(string s)
    {
        var result=new List<(int,int)>();int Line(int at)=>s.AsSpan(0,Math.Min(at,s.Length)).Count('\n');
        var at=0;
        try
        {
            while(true)
            {
                at=ShardSyntax.Skip(s,at);
                if(at>=s.Length||s[at]=='<')break;
                var lineEnd=s.IndexOf('\n',at);if(lineEnd<0)lineEnd=s.Length;
                int end;
                if(s.AsSpan(at).StartsWith("@{"))end=ShardSyntax.CloseBrace(s,at+1);
                else if(s.AsSpan(at).StartsWith("@action")||s.AsSpan(at).StartsWith("@load"))
                {
                    var from=at;var open=s.IndexOf('(',at,lineEnd-at);
                    if(s.AsSpan(at).StartsWith("@action")&&open>=0)from=ShardSyntax.CloseHeader(s,open);
                    var body=from;
                    while(body<s.Length&&s[body]!='{'&&!(s[body]=='='&&body+1<s.Length&&s[body+1]=='>')&&!(s[body]=='\n'&&body+1<s.Length&&(s[ShardSyntax.Skip(s,body)]=='@'||s[ShardSyntax.Skip(s,body)]=='<')))body++;
                    if(body>=s.Length||s[body]=='\n'){at=body;continue;}
                    if(s[body]=='{')end=ShardSyntax.CloseBrace(s,body);
                    else{end=ShardSyntax.ExpressionEnd(s,body+2);if(end<s.Length&&s[end]==';')end++;}
                }
                else{at=lineEnd;continue;}
                // The last line stays visible, so a body shows as "header ... }".
                var last=Line(end)-(end>0&&s[end-1]=='}'?1:0);
                if(last>Line(at))result.Add((Line(at),last));
                at=end;
            }
        }
        catch(ArgumentException){}
        return result;
    }
}
