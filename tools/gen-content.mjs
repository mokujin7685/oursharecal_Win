// 웹 guide.js · patchNotes.js 의 배열을 꺼내 Assets/content.json 으로 (node tools/gen-content.mjs <calendar-front>)
import fs from 'node:fs';
import path from 'node:path';
const front = process.argv[2];
const dir = path.join(front, 'src/features/settings');
function arr(file, name) {
  const s = fs.readFileSync(path.join(dir, file), 'utf8');
  const i = s.indexOf(`export const ${name} = [`);
  let j = s.indexOf('[', i), d = 0, k = j;
  for (; k < s.length; k++) { const c = s[k]; if (c === '[') d++; else if (c === ']' && --d === 0) break; }
  return Function(`return ${s.slice(j, k + 1)}`)();
}
const out = { patchNotes: arr('patchNotes.js', 'PATCH_NOTES'), guide: arr('guide.js', 'GUIDE'), greetings: arr('guide.js', 'GREETINGS') };
fs.writeFileSync(path.join(path.dirname(new URL(import.meta.url).pathname.replace(/^\/(\w:)/, '$1')), '../ourShareCal_WIN/Assets/content.json'), JSON.stringify(out, null, 1));
console.log(out.patchNotes.length, out.guide.length, out.greetings.length);
