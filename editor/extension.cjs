const vscode=require('vscode');const fs=require('node:fs');const path=require('node:path');const {Bridge,projectFor}=require('./bridge.cjs');
const dependencyRoot=path.join(__dirname,fs.existsSync(path.join(__dirname,'vendor'))?'vendor/node_modules':'node_modules');module.paths.unshift(dependencyRoot);
const crypto=require('node:crypto');
const {LanguageClient}=require('vscode-languageclient/node');
let client;
async function activate(context){
 const output=vscode.window.createOutputChannel('Shard',{log:true});const diagnostics=vscode.languages.createDiagnosticCollection('shard-csharp');const bridges=new Map();const synchronized=new Map();
 context.subscriptions.push(output,diagnostics,{dispose(){for(const bridge of bridges.values())bridge.dispose();}});
 function project(document){const folder=vscode.workspace.getWorkspaceFolder(document.uri);if(!folder)throw new Error('Open the project folder first.');return projectFor(document.uri.fsPath,folder.uri.fsPath);}
 function bridge(document){
  if(!vscode.workspace.isTrusted)throw new Error('Trust this workspace before running Shard tooling.');
  const file=project(document);if(bridges.has(file))return bridges.get(file);
  const bundled=path.join(context.extensionPath,'server/Shard.Compiler.dll');
  let compiler=fs.existsSync(bundled)?bundled:path.join(context.extensionPath,'../src/Shard.Compiler/bin/Debug/net10.0/Shard.Compiler.dll');
  if(!fs.existsSync(compiler))throw new Error('Build Shard.Compiler first.');
  if(compiler!==bundled){const hash=crypto.createHash('sha256').update(fs.readFileSync(compiler)).digest('hex').slice(0,16);const cache=path.join(path.dirname(file),'obj/shard/editor-server',hash);if(!fs.existsSync(path.join(cache,'Shard.Compiler.dll')))fs.cpSync(path.dirname(compiler),cache,{recursive:true});compiler=path.join(cache,'Shard.Compiler.dll');}
  const worker=new Bridge(compiler,path.dirname(file),output);bridges.set(file,worker);return worker;
 }
 async function analyze(document,position,operation){return bridge(document).request(document,position,operation);}
 async function projection(document){
  const version=document.version;const data=await analyze(document,0,'projection');
  return {uri:document.uri,fileName:document.fileName,isUntitled:document.isUntitled,languageId:'svelte',version,isDirty:document.isDirty,isClosed:document.isClosed,eol:document.eol,lineCount:document.lineCount,
   getText:range=>range?data.frontend.slice(document.offsetAt(range.start),document.offsetAt(range.end)):data.frontend,
   save:document.save.bind(document),positionAt:document.positionAt.bind(document),offsetAt:document.offsetAt.bind(document),lineAt:document.lineAt.bind(document),validateRange:document.validateRange.bind(document),validatePosition:document.validatePosition.bind(document),getWordRangeAtPosition:document.getWordRangeAtPosition.bind(document)};
 }
 // The Svelte language server applies the project's tsconfig (paths, shard.d.ts) only to files that exist on disk.
 // Every open .shard gets a mirror under obj/shard/editor/; tsconfig "rootDirs" keeps its relative imports working.
 const MIRROR='/obj/shard/editor/';const mirrors=new Map();
 function mirrorUri(uri){
  const key=uri.toString();if(mirrors.has(key))return mirrors.get(key);let result;
  try{const folder=vscode.workspace.getWorkspaceFolder(uri);const root=path.dirname(projectFor(uri.fsPath,folder.uri.fsPath));const relative=path.relative(root,uri.fsPath);if(relative.startsWith('..')||path.isAbsolute(relative))throw new Error('outside');result=vscode.Uri.file(path.join(root,'obj/shard/editor',relative+'.svelte'));}
  catch{result=uri.with({path:uri.path+'.svelte'});}
  mirrors.set(key,result);return result;
 }
 function writeMirror(document,text){const target=mirrorUri(document.uri);if(!target.path.includes(MIRROR))return;try{if(!fs.existsSync(target.fsPath)){fs.mkdirSync(path.dirname(target.fsPath),{recursive:true});fs.writeFileSync(target.fsPath,text);}}catch(error){output.appendLine(error.message);}}
 function removeMirror(document){const target=mirrorUri(document.uri);if(target.path.includes(MIRROR))try{fs.rmSync(target.fsPath,{force:true});}catch{}}
 const sourceUri=uri=>{if(!uri.path.endsWith('.shard.svelte'))return uri;const plain=uri.path.slice(0,-7),index=plain.lastIndexOf(MIRROR);return uri.with({path:index<0?plain:plain.slice(0,index)+'/'+plain.slice(index+MIRROR.length)});};
 function synchronize(document,send){const key=document.uri.toString(),snapshot=projection(document);const task=(synchronized.get(key)||Promise.resolve()).then(async()=>{const value=await snapshot;writeMirror(document,value.getText());return send(value);});synchronized.set(key,task);return task;}
 const mapped=value=>Array.isArray(value)?value.map(mapped):value?.uri?new vscode.Location(sourceUri(value.uri),value.range):value?.targetUri?{...value,targetUri:sourceUri(value.targetUri)}:value;
 const range=item=>new vscode.Range(item.line,item.column,item.line,item.column+item.length);
 async function csharp(document,position,operation){const info=await analyze(document,position,operation);return {info,server:document.offsetAt(position)<info.serverEnd};}
 async function report(document){try{const version=document.version;const data=await analyze(document,0,'diagnostics');if(!document.isClosed&&document.version===version)diagnostics.set(document.uri,(data.diagnostics||[]).map(d=>new vscode.Diagnostic(range(d),d.message,vscode.DiagnosticSeverity.Error)));}catch(error){output.appendLine(error.message);}}
 context.subscriptions.push(vscode.workspace.onDidCloseTextDocument(doc=>diagnostics.delete(doc.uri)));
 const serverMeta=JSON.parse(fs.readFileSync(path.join(dependencyRoot,'svelte-language-server/package.json'),'utf8'));
 const server=path.resolve(dependencyRoot,'svelte-language-server',typeof serverMeta.bin==='string'?serverMeta.bin:Object.values(serverMeta.bin)[0]);
 client=new LanguageClient('shard-svelte','Shard Svelte',{command:'node',args:[server,'--stdio'],options:{env:{...process.env}}},{
  documentSelector:[{scheme:'file',language:'shard'}],outputChannel:output,
  uriConverters:{code2Protocol:uri=>(uri.path.endsWith('.shard')?mirrorUri(uri):uri).toString(),protocol2Code:uri=>sourceUri(vscode.Uri.parse(uri))},
  middleware:{
   async sendRequest(type,param,token,next){if(param?.textDocument?.uri)await synchronized.get(sourceUri(vscode.Uri.parse(param.textDocument.uri)).toString());return next(type,param,token);},
   async didOpen(document,next){try{await synchronize(document,next);void report(document);}catch(e){output.appendLine(e.message);}},
   async didChange(event,next){try{await synchronize(event.document,document=>client.sendNotification('textDocument/didChange',{textDocument:{uri:client.code2ProtocolConverter.asUri(document.uri),version:document.version},contentChanges:[{text:document.getText()}]}));void report(event.document);}catch(e){output.appendLine(e.message);}},
   async didClose(document,next){try{return await next(await projection(document));}catch{}finally{removeMirror(document);}},
   handleDiagnostics(uri,items,next){next(sourceUri(uri),items);},
   async provideCompletionItem(document,position,request,token,next){
    try{const {info,server}=await csharp(document,position,'completion');if(server)return(info.completions||[]).map(item=>{const value=new vscode.CompletionItem(item.label);value.detail=item.detail;if(item.snippet)value.insertText=new vscode.SnippetString(item.snippet);if(typeof item.length==='number'){value.kind=vscode.CompletionItemKind.Keyword;value.range=new vscode.Range(document.positionAt(item.start),document.positionAt(item.start+item.length));}return value;});return next(await projection(document),position,request,token);}catch(e){output.appendLine(e.message);return[];}
   },
   async provideHover(document,position,token,next){try{const {info,server}=await csharp(document,position,'hover');if(server){if(!info.hover&&!info.note)return null;const text=new vscode.MarkdownString();if(info.hover)text.appendCodeblock(info.hover,'csharp');if(info.note)text.appendMarkdown(info.note);return new vscode.Hover(text);}return next(await projection(document),position,token);}catch{return null;}},
   async provideDefinition(document,position,token,next){try{const {info,server}=await csharp(document,position,'definition');if(server)return(info.definitions||[]).map(d=>new vscode.Location(vscode.Uri.file(d.file),range(d)));return mapped(await next(await projection(document),position,token));}catch{return[];}},
   async provideReferences(document,position,request,token,next){try{return mapped(await next(await projection(document),position,request,token));}catch{return[];}},
   async provideRenameEdits(document,position,name,token,next){try{const {info,server}=await csharp(document,position,'rename');const edit=new vscode.WorkspaceEdit();if(server){for(const item of info.edits||[])edit.replace(vscode.Uri.file(item.file),range(item),name);return edit;}const result=await next(await projection(document),position,name,token);if(result)for(const [uri,edits]of result.entries())edit.set(sourceUri(uri),edits);return edit;}catch{return null;}},
   // The Svelte server folds the markup only; the server part's bodies fold through the Shard worker.
   async provideFoldingRanges(document,context,token,next){let svelte=[],shard=[];try{svelte=await next(await projection(document),context,token)||[];}catch{}try{shard=((await analyze(document,0,'folding')).folds||[]).map(f=>new vscode.FoldingRange(f.start,f.end,vscode.FoldingRangeKind.Region));}catch(e){output.appendLine(e.message);}return [...shard,...svelte];},
   // Format Document: the Shard worker formats declarations and C# (or declines when the page does not parse),
   // Prettier with the Svelte plugin formats the markup. A project Prettier config wins over Shard's defaults.
   async provideDocumentFormattingEdits(document){try{
    const original=document.getText();const result=await analyze(document,0,'format');if(typeof result.text!=='string')return[];
    let text=result.text;const markup=text.slice(result.markupStart);
    if(markup.trim())try{
     const formatted=await require('./markup.cjs').formatMarkup(markup,document.uri.fsPath,document.eol===vscode.EndOfLine.CRLF);
     text=text.slice(0,result.markupStart)+formatted;
    }catch(e){output.appendLine('Markup not formatted: '+e.message);}
    return text===original?[]:[vscode.TextEdit.replace(new vscode.Range(document.positionAt(0),document.positionAt(original.length)),text)];
   }catch(e){output.appendLine(e.message);return[];}},
   provideDocumentRangeFormattingEdits(){return[];}
  }
 });
 await client.start();context.subscriptions.push({dispose:()=>client.stop()});
 for(const [command,action]of[
  ['shard.build',async doc=>{const file=project(doc);await vscode.tasks.executeTask(new vscode.Task({type:'shard'},vscode.TaskScope.Workspace,'Build','Shard',new vscode.ProcessExecution('dotnet',['build',file,'-fl','-flp:LogFile='+path.join(path.dirname(file),'obj/shard/editor-build.log')+';Verbosity=minimal']),'$msCompile'));}],
  ['shard.server',async doc=>{const file=project(doc),generated=path.join(path.dirname(file),'obj/shard');const pages=JSON.parse(fs.readFileSync(path.join(generated,'pages.json'),'utf8'));const key=path.relative(path.join(path.dirname(file),'apps'),doc.uri.fsPath).replaceAll('\\','/').slice(0,-6).toLowerCase();const page=pages.find(p=>p.key===key);if(!page)throw new Error('Build the project first.');await vscode.window.showTextDocument(await vscode.workspace.openTextDocument(path.join(generated,page.type.split('.').at(-1)+'.g.cs')),vscode.ViewColumn.Beside);}]
 ])context.subscriptions.push(vscode.commands.registerCommand(command,async()=>{try{const doc=vscode.window.activeTextEditor?.document;if(!doc||doc.languageId!=='shard')throw new Error('Open a .shard file first.');if(!vscode.workspace.isTrusted)throw new Error('Trust the workspace first.');await doc.save();await action(doc);}catch(e){vscode.window.showErrorMessage(e.message);}}));
}
async function deactivate(){if(client)await client.stop();}
module.exports={activate,deactivate};
