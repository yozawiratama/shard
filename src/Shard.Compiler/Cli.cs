using Shard.Compiler;
try
{
    if(args.Length!=3)throw new ArgumentException("Usage: Shard.Compiler extract <project> <output> | types <assembly> <output> | language <project> --stdio");
    switch(args[0])
    {
        case "extract":Generator.Extract(Path.GetFullPath(args[1]),Path.GetFullPath(args[2]));break;
        case "types":Contracts.Export(Path.GetFullPath(args[1]),Path.GetFullPath(args[2]));break;
        case "language":await LanguageTools.Serve(Path.GetFullPath(args[1]));break;
        default:throw new ArgumentException("Unknown command.");
    }
    return 0;
}
catch(Exception error){Console.Error.WriteLine(error.Message);return 1;}
