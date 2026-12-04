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
    await replace(text);const position=document.positionAt(text.indexOf(needle)+needle.length);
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
  await vscode.commands.executeCommand('shard.server');
  const projected = vscode.window.visibleTextEditors.find(editor => editor.document.uri.fsPath.endsWith('.g.cs'));
  assert.ok(projected, 'generated C# document must open beside the Shard file');
  assert.ok(projected.document.getText().includes('#line'));
  assert.ok(projected.document.getText().includes('public Data Load()'));
  checks.push('open generated C# in editor');
  await vscode.window.showTextDocument(document, vscode.ViewColumn.One);
  const result = new Promise((resolve, reject) => {
    const timeout = setTimeout(() => { subscription.dispose(); reject(new Error('Build task did not finish within 90 seconds')); }, 90000);
    const subscription = vscode.tasks.onDidEndTaskProcess(event => {
      if (event.execution.task.source !== 'Shard') return;
      clearTimeout(timeout);
      subscription.dispose();
      resolve(event.exitCode);
    });
  });
  await vscode.commands.executeCommand('shard.build');
  const exitCode=await result;assert.equal(exitCode,0,'editor build command must finish successfully: '+(exitCode===0?'':fs.readFileSync(path.join(root,'samples/Hello/obj/shard/editor-build.log'),'utf8')));
  checks.push('build task executed with exit 0');
  fs.mkdirSync(path.join(root, 'artifacts'), {recursive:true});
  fs.writeFileSync(path.join(root,'artifacts/editor-host-result.json'),JSON.stringify({status:'passed',version:vscode.version,checks},null,2));
  console.log('Shard Extension Host checks passed: ' + checks.join(', '));
};
