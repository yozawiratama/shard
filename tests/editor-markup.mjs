// FMT-1: markup formatting (editor/markup.cjs). Svelte blocks and touching component tags get room to break
// lines; text between plain HTML tags, script, style, pre and textarea keep their exact whitespace.
import assert from 'node:assert/strict';
import {createRequire} from 'node:module';
const {loosen,formatMarkup}=createRequire(import.meta.url)('../editor/markup.cjs');
const checks=[];const file='samples/Hello/apps/Todo.shard';
// ---- normal: the each block from a real page ----
const glued='<ul>\n  {#each items as todo (todo.id)}<li>\n      <span class:done={todo.done}>{todo.text}</span>\n      <Form action={setDone} values={{ id: todo.id, done: !todo.done }} class="row"><Submit>{todo.done ? \'Buka lagi\' : \'Selesai\'}</Submit></Form>\n    </li>{:else}<li>Belum ada tugas.</li>{/each}\n</ul>\n';
const tidy='<ul>\n  {#each items as todo (todo.id)}\n    <li>\n      <span class:done={todo.done}>{todo.text}</span>\n      <Form action={setDone} values={{ id: todo.id, done: !todo.done }} class="row">\n        <Submit>{todo.done ? \'Buka lagi\' : \'Selesai\'}</Submit>\n      </Form>\n    </li>\n  {:else}\n    <li>Belum ada tugas.</li>\n  {/each}\n</ul>\n';
assert.equal(await formatMarkup(glued,file,false),tidy,'each block and touching components break into lines');
assert.equal(await formatMarkup(tidy,file,false),tidy,'idempotent');
assert.equal(await formatMarkup(glued.replaceAll('\n','\r\n'),file,true),tidy.replaceAll('\n','\r\n'),'CRLF kept');
checks.push('each/else blocks and touching component tags formatted, idempotent, CRLF');
// ---- edge: whitespace that renders is not invented ----
for(const kept of ['<p>teks <b>tebal</b><i>miring</i> lanjut</p>\n','<pre>{#if a}<b>x</b>{/if}</pre>\n','<textarea><Form></Form></textarea>\n','<script>\n  const s = "{#each}<li>";\n  const t = "<A><B>";\n</script>\n','<style>\n  a > b {\n    color: red;\n  }\n</style>\n'])
 assert.equal(loosen(kept),kept,'untouched: '+kept.split('\n')[0]);
checks.push('inline HTML text, pre, textarea, script and style untouched');
// ---- gagal: broken markup throws (the extension then keeps the markup as it was) ----
await assert.rejects(formatMarkup('<ul>{#each items as x}<li>{/if}</ul>\n',file,false),'broken markup is rejected');
checks.push('broken markup rejected');
console.log(JSON.stringify({status:'passed',checks}));
