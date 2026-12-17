const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vscode = require('vscode');

exports.run = async function () {
  const root = path.resolve(__dirname, '..');
  const checks = [];
  const file = path.join(root, 'samples/Hello/apps/Index.shard');
  const document = await vscode.workspace.openTextDocument(file);
  assert.equal(document.languageId, 'shard');
  checks.push('language registration');
  await vscode.window.showTextDocument(document);
  const extension = vscode.extensions.getExtension('shard-local.shard-language');
  assert.ok(extension, 'development extension must be loaded');
  await extension.activate();
  assert.ok(extension.isActive);
  checks.push('extension activation');
  const commands = await vscode.commands.getCommands(true);
  assert.ok(commands.includes('shard.build'));
  assert.ok(commands.includes('shard.server'));
  checks.push('command registration');
  const original=document.getText();
  async function replace(text){const edit=new vscode.WorkspaceEdit();edit.replace(document.uri,new vscode.Range(document.positionAt(0),document.positionAt(document.getText().length)),text);assert.ok(await vscode.workspace.applyEdit(edit));}
  async function completionAt(text,needle,expected){
    // Offsets come from the document itself: VS Code keeps the file's own line endings (CRLF on a Windows checkout), not those of the text passed in.
    await replace(text);const position=document.positionAt(document.getText().indexOf(needle)+needle.length);
    let found=false;
    for(let attempt=0;attempt<12;attempt++){
      const result=await vscode.commands.executeCommand('vscode.executeCompletionItemProvider',document.uri,position,'.');
      if(result?.items.some(item=>(typeof item.label==='string'?item.label:item.label.label)===expected)){found=true;break;}
      await new Promise(resolve=>setTimeout(resolve,400));
    }
    assert.ok(found,'Completion missing: '+expected);
  }
  try{
    await completionAt('@{\npublic record Data(string Message);\npublic Data Load()=>new("hello");\nprivate string Probe()=>"hello".;\n}\n<h1>Hello</h1>','"hello".','Length');
    checks.push('C# semantic member completion');
    await completionAt('@{}\n<script lang="ts">\nlet editorValue="hello";\neditorValue.\n</script>\n<h1>Hello</h1>','editorValue.','toUpperCase');
    checks.push('Svelte/TypeScript member completion');
  }finally{await replace(original);await document.save();}
  // AX: a page with no using, a page attribute, 'shard:page' and 'shard:layout' must be clean and typed in the editor.
  {
    const login=await vscode.workspace.openTextDocument(path.join(root,'samples/Hello/apps/demo/Login.shard'));await vscode.window.showTextDocument(login);
    const source=login.getText();const at=(needle,offset=0)=>login.positionAt(source.indexOf(needle)+offset);
    const wait=async(probe,message)=>{for(let attempt=0;attempt<40;attempt++){if(await probe())return;await new Promise(resolve=>setTimeout(resolve,500));}assert.fail(typeof message==='function'?message():message);};
    const hoverText=async position=>((await vscode.commands.executeCommand('vscode.executeHoverProvider',login.uri,position))||[]).flatMap(h=>h.contents).map(c=>typeof c==='string'?c:c.value).join('\n');
    let last='';await wait(async()=>(last=await hoverText(at('{ login, logout }',3))).includes('ActionRef'),()=>"'shard:page' import is not typed in the editor: "+JSON.stringify(last)+' diag='+JSON.stringify(vscode.languages.getDiagnostics(login.uri).map(d=>d.message)));
    await wait(async()=>{const result=await vscode.commands.executeCommand('vscode.executeCompletionItemProvider',login.uri,at('{#if layout.',12),'.');return result?.items.some(item=>(typeof item.label==='string'?item.label:item.label.label)==='signedIn');},"useLayout() from 'shard:layout' is not typed in the editor");
    await wait(async()=>(await hoverText(at('SignIn("Demo"',2))).includes('SignIn'),'C# hover on a page base helper');
    const problems=vscode.languages.getDiagnostics(login.uri).filter(d=>d.severity===vscode.DiagnosticSeverity.Error);
    assert.deepEqual(problems.map(d=>d.message),[],'Login.shard must have no editor errors');
    checks.push('authoring: no-using page, @attribute, shard:page and shard:layout are clean and typed');
    // EXT-1: declaration headers answer as Shard, through the real completion and hover providers.
    let offered=[];await wait(async()=>{const result=await vscode.commands.executeCommand('vscode.executeCompletionItemProvider',login.uri,at('@action',1));offered=result?.items||[];return offered.some(item=>item.label==='@action');},()=>'directive completion missing: '+JSON.stringify(offered.slice(0,8).map(item=>item.label)));
    const directive=offered.find(item=>item.label==='@action');const span=directive.range?.replacing||directive.range;
    assert.equal(span?.start.character,at('@action').character,'completion replaces the typed "@" instead of doubling it');
    assert.ok(directive.insertText instanceof vscode.SnippetString,'@action inserts a skeleton');
    assert.ok(!offered.some(item=>item.label==='Console'),'no C# symbols in a declaration header');
    await wait(async()=>(last=await hoverText(at('@action',2))).includes('server action'),()=>'hover on @action: '+JSON.stringify(last));
    await wait(async()=>(last=await hoverText(at('anyone',2))).includes('not signed in'),()=>'hover on anyone: '+JSON.stringify(last));
    checks.push('declarations: directive completion with skeleton, hover on directive and access clause');
    // Shard declarations are coloured as Shard, their bodies as C#, the component as TypeScript.
    const tokens=await vscode.commands.executeCommand('_workbench.captureSyntaxTokens',login.uri);
    assert.ok(Array.isArray(tokens)&&tokens.length>0,'syntax tokens are available');
    const scopeOf=text=>tokens.find(token=>token.c.trim()===text)?.t||'';
    assert.match(scopeOf('@action'),/keyword\.control\.directive\.shard/,'@action is a Shard directive');
    assert.match(scopeOf('login'),/entity\.name\.function\.shard/,'action name');
    assert.match(scopeOf('anyone'),/keyword\.other\.access\.shard/,'access clause');
    assert.match(scopeOf('SignIn'),/source\.cs|\.cs\b/,'the action body is C#: '+scopeOf('SignIn'));
    assert.match(scopeOf('useLayout'),/\.ts\b/,'the script is TypeScript');
    // Both braces of an action body are Shard punctuation, so VS Code pairs them (one colour, no red "unmatched").
    const braces=tokens.filter(token=>/punctuation\.section\.block\.(begin|end)\.shard/.test(token.t)).map(token=>token.c.trim());
    assert.deepEqual(braces,["{","}","{","}"],"action body braces: "+JSON.stringify(tokens.filter(token=>/[{}]/.test(token.c)).map(token=>token.c+" "+token.t)));
    const folded=await vscode.commands.executeCommand("vscode.executeFoldingRangeProvider",login.uri);
    const lineOf=needle=>login.positionAt(source.indexOf(needle)).line;
    assert.ok(folded?.some(range=>range.start===lineOf("@action login")),"@action can be collapsed: "+JSON.stringify(folded));
    assert.ok(folded?.some(range=>range.start===lineOf("<svelte:head>")),"markup still folds through the Svelte server");
    checks.push('syntax colouring: Shard declarations, C# bodies, TypeScript script');
    // Format Document: declarations and C# by the Shard worker, markup by Prettier; the page is not saved.
    const messy=source.replace('@action logout() requires SignedIn {','@action   logout( )   requires  SignedIn{').replace('await SignOut("Demo");','await SignOut( "Demo" );').replace('<Field name="account" label="Akun" />','<Field   name="account"   label="Akun"/>');
    assert.notEqual(messy,source,'sample changed');const eol=source.includes('\r\n')?'\r\n':'\n';
    {const edit=new vscode.WorkspaceEdit();edit.replace(login.uri,new vscode.Range(login.positionAt(0),login.positionAt(login.getText().length)),messy);assert.ok(await vscode.workspace.applyEdit(edit));}
    const formatEdits=await vscode.commands.executeCommand('vscode.executeFormatDocumentProvider',login.uri,{tabSize:4,insertSpaces:true});
    assert.ok(formatEdits?.length,'format returns edits');
    {const edit=new vscode.WorkspaceEdit();edit.set(login.uri,formatEdits);assert.ok(await vscode.workspace.applyEdit(edit));}
    const formatted=login.getText();
    assert.ok(formatted.includes('@action logout() requires SignedIn {'+eol+'    await SignOut("Demo");'),'declaration and body formatted: '+formatted.slice(0,400));
    assert.ok(formatted.includes('<Field name="account" label="Akun" />'),'markup formatted by Prettier');
    assert.ok(formatted.includes("import { Form, Field, Submit } from '@shard/svelte';"),'single quotes kept in the script');
    assert.ok(formatted.includes('Akun demo — Shard'),'non-ASCII text survives');
    {const edit=new vscode.WorkspaceEdit();edit.replace(login.uri,new vscode.Range(login.positionAt(0),login.positionAt(login.getText().length)),source);assert.ok(await vscode.workspace.applyEdit(edit));assert.ok(await login.save());}
    assert.equal(login.getText(),source,'page restored');
    checks.push('format document: declarations, C# and markup');
    // Evidence of its own: the build-task step below depends on the installed VS Code version.
    fs.mkdirSync(path.join(root,'artifacts'),{recursive:true});fs.writeFileSync(path.join(root,'artifacts/editor-host-authoring.json'),JSON.stringify({status:'passed',version:vscode.version,checks},null,2));
    await vscode.window.showTextDocument(document);
  }
  await vscode.commands.executeCommand('shard.server');
  const projected = vscode.window.visibleTextEditors.find(editor => editor.document.uri.fsPath.endsWith('.g.cs'));
  assert.ok(projected, 'generated C# document must open beside the Shard file');
  assert.ok(projected.document.getText().includes('#line'));
  assert.ok(projected.document.getText().includes('Task<Data> Load()'),'the generated C# contains the page Load');
  checks.push('open generated C# in editor');
  await vscode.window.showTextDocument(document, vscode.ViewColumn.One);
  // The generated C# pane can take focus back after this call (seen on VS Code 1.149). The command acts on the active editor and reports a wrong one as a notification, so close that pane and ask again until the page is active.
  for(let attempt=0;attempt<50&&vscode.window.activeTextEditor?.document!==document;attempt++){if(vscode.window.activeTextEditor?.document.uri.fsPath.endsWith('.g.cs'))await vscode.commands.executeCommand('workbench.action.closeActiveEditor');await new Promise(resolve=>setTimeout(resolve,200));await vscode.window.showTextDocument(document, vscode.ViewColumn.One);}
  assert.equal(vscode.window.activeTextEditor?.document,document,'the Shard page must be the active editor before building; active='+(vscode.window.activeTextEditor?vscode.window.activeTextEditor.document.uri.toString():'none')+' visible='+vscode.window.visibleTextEditors.map(e=>path.basename(e.document.uri.fsPath)+'@'+e.viewColumn).join(','));
  // Phase is reported on timeout so a hang can be told apart: task never started, process never started, or build too slow.
  let phase='task not started',activeAtCall='?';const watchers=[vscode.tasks.onDidStartTask(()=>{phase='task started, process not started';}),vscode.tasks.onDidStartTaskProcess(()=>{phase='build process running';})];
  const result = new Promise((resolve, reject) => {
    const timeout = setTimeout(() => { subscription.dispose(); reject(new Error('Build task did not finish within 90 seconds ('+phase+'; active editor at call: '+activeAtCall+'; unsaved: '+vscode.workspace.textDocuments.filter(d=>d.isDirty).map(d=>path.basename(d.uri.fsPath)).join(',')+')')); }, 90000);
    const subscription = vscode.tasks.onDidEndTaskProcess(event => {
      if (event.execution.task.source !== 'Shard') return;
      clearTimeout(timeout);
      subscription.dispose();
      resolve(event.exitCode);
    });
  });
  activeAtCall=vscode.window.activeTextEditor?path.basename(vscode.window.activeTextEditor.document.uri.fsPath):'none';
  await vscode.commands.executeCommand('shard.build');
  const exitCode=await result;watchers.forEach(w=>w.dispose());assert.equal(exitCode,0,'editor build command must finish successfully: '+(exitCode===0?'':fs.readFileSync(path.join(root,'samples/Hello/obj/shard/editor-build.log'),'utf8')));
  checks.push('build task executed with exit 0');
  fs.mkdirSync(path.join(root, 'artifacts'), {recursive:true});
  fs.writeFileSync(path.join(root,'artifacts/editor-host-result.json'),JSON.stringify({status:'passed',version:vscode.version,checks},null,2));
  console.log('Shard Extension Host checks passed: ' + checks.join(', '));
};
