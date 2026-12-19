// lucide-react-native 아이콘 → WPF 경로 데이터 (ourShareCal_WIN/Ui/Icons.g.cs)
// 사용: node tools/gen-icons.mjs <calendar-front 폴더>
import { readFileSync, writeFileSync } from 'node:fs';
import { pathToFileURL } from 'node:url';
import path from 'node:path';

const front = process.argv[2];
const names = `AlignLeft ArrowDown ArrowLeft Bell BellOff BellRing BookOpen CalendarCheck CalendarClock CalendarCog CalendarDays CalendarPlus CalendarRange CalendarX Camera Check ChevronDown ChevronLeft ChevronRight ChevronUp Circle CircleCheck Clock Copy Download Eye EyeOff FileText FileUp ImagePlus Images Info KeyRound LayoutGrid LayoutList ListTodo LogOut MapPin Maximize2 Megaphone MessageCircle MessageSquare MessageSquareText Minus MonitorCog Moon MoonStar Paintbrush Palette PanelLeftClose PanelLeftOpen PanelRightClose PanelRightOpen PanelTop PanelsLeftRight Paperclip Pencil Plus RefreshCw Repeat RotateCcw Search SendHorizontal Settings ShieldCheck ShieldOff SquarePen Sun Sunrise Trash2 Type UnfoldHorizontal User UserCheck UserPen UserPlus UserRound UserX Users Vibrate X Zap Thermometer Flower Star Lock Mail ExternalLink Globe MoreHorizontal Smile Upload Link Shield`.split(/\s+/);
const kebab = (n) => n.replace(/([a-z0-9])([A-Z])/g, '$1-$2').replace(/([a-zA-Z])(\d)/g, '$1-$2').toLowerCase();
const f = (v) => Number(v);

function toPath([tag, a]) {
	switch (tag) {
		case 'path': return fixPath(a.d);
		case 'circle': { const [cx, cy, r] = [f(a.cx), f(a.cy), f(a.r)]; return `M${cx - r},${cy}A${r},${r} 0 1 0 ${cx + r},${cy}A${r},${r} 0 1 0 ${cx - r},${cy}Z`; }
		case 'ellipse': { const [cx, cy, rx, ry] = [f(a.cx), f(a.cy), f(a.rx), f(a.ry)]; return `M${cx - rx},${cy}A${rx},${ry} 0 1 0 ${cx + rx},${cy}A${rx},${ry} 0 1 0 ${cx - rx},${cy}Z`; }
		case 'line': return `M${a.x1},${a.y1}L${a.x2},${a.y2}`;
		case 'polyline': case 'polygon': { const p = a.points.trim().split(/[\s,]+/); let s = `M${p[0]},${p[1]}`; for (let i = 2; i < p.length; i += 2) s += `L${p[i]},${p[i + 1]}`; return tag === 'polygon' ? s + 'Z' : s; }
		case 'rect': {
			const [x, y, w, h] = [f(a.x ?? 0), f(a.y ?? 0), f(a.width), f(a.height)];
			const r = Math.min(f(a.rx ?? a.ry ?? 0), w / 2, h / 2);
			if (!r) return `M${x},${y}H${x + w}V${y + h}H${x}Z`;
			return `M${x + r},${y}H${x + w - r}A${r},${r} 0 0 1 ${x + w},${y + r}V${y + h - r}A${r},${r} 0 0 1 ${x + w - r},${y + h}H${x + r}A${r},${r} 0 0 1 ${x},${y + h - r}V${y + r}A${r},${r} 0 0 1 ${x + r},${y}Z`;
		}
		default: throw new Error('unknown ' + tag);
	}
}

const out = [];
for (const n of names) {
	const file = path.join(front, 'node_modules/lucide-react-native/dist/esm/icons', kebab(n) + '.mjs');
	let node;
	try {
		// 모듈은 react-native 를 불러오므로 import 하지 않고 node: [...] 부분만 읽는다
		let text = readFileSync(file, 'utf8');
		// 별칭 아이콘: export { default } from './다른-아이콘.mjs'
		const alias = text.match(/from '\.\/([\w-]+\.mjs)'/);
		if (alias && !text.includes('node: ')) text = readFileSync(path.join(path.dirname(file), alias[1]), 'utf8');
		const start = text.indexOf('node: ') + 6;
		// 짝이 맞는 ] 까지 (뒤에 aliases: [...] 가 더 있을 수 있다)
		let depth = 0, end = start;
		for (; end < text.length; end++) {
			if (text[end] === '[') depth++;
			else if (text[end] === ']' && --depth === 0) break;
		}
		node = new Function('return ' + text.slice(start, end + 1))();
	} catch (e) { console.error('missing', n, kebab(n), e.message); continue; }
	const d = node.map(toPath).join(' ');
	out.push(`        ["${n}"] = "${d}",`);
}
const cs = `// 자동 생성: tools/gen-icons.mjs (lucide 아이콘, 24×24, 선 굵기 2)
namespace ourShareCal_WIN.Ui;

public static partial class Icons
{
    static readonly Dictionary<string, string> Data = new()
    {
${out.join('\n')}
    };
}
`;
writeFileSync(path.join(path.dirname(new URL(import.meta.url).pathname.replace(/^\/(\w:)/, '$1')), '../ourShareCal_WIN/Ui/Icons.g.cs'), cs);
console.log('icons', out.length);

// 각 path 의 첫 'm' 은 SVG 에서 절대 좌표 → 이어 붙이면 상대가 되므로 'M' 으로.
// 붙여 쓴 호 플래그(a2 2 0 00-2-2)는 WPF 가 못 읽으므로 띄운다.
function fixPath(d) {
	d = d.trim().replace(/^m\s*(-?(?:\d+\.?\d*|\.\d+))[\s,]*(-?(?:\d+\.?\d*|\.\d+))\s*(.*)$/s, (_, x, y, rest) => `M${x} ${y} ${/^[-.\d]/.test(rest) ? 'l' : ''}${rest}`);
	return d.replace(/([aA])([^a-zA-Z]+)/g, (_, cmd, args) => {
		const nums = [];
		const re = /-?(?:\d+\.?\d*|\.\d+)(?:e-?\d+)?/g;
		let i = 0, m;
		// 인자 7개마다 4·5번째는 플래그(0/1 한 글자)
		const src = args.replace(/,/g, ' ');
		let pos = 0;
		while (pos < src.length) {
			while (pos < src.length && src[pos] === ' ') pos++;
			if (pos >= src.length) break;
			const k = i % 7;
			if (k === 3 || k === 4) { nums.push(src[pos]); pos++; i++; continue; }
			re.lastIndex = pos;
			m = re.exec(src);
			if (!m || m.index !== pos) break;
			nums.push(m[0]); pos = re.lastIndex; i++;
		}
		return cmd + nums.join(' ') + ' ';
	});
}
