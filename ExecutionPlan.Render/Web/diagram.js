// Draws the plan written by WebDiagram: layout as in DiagramLayout, painting as in DiagramView
// A comment that is only a name points to the C# original
(async function () {
    'use strict';

    // Reverse of WebDiagram.WritePacked
    async function unpack(base64) {
        const text = atob(base64), bytes = new Uint8Array(text.length);
        for (let i = 0; i < text.length; i++) bytes[i] = text.charCodeAt(i);
        return new Response(new Blob([bytes]).stream().pipeThrough(new DecompressionStream('gzip'))).text();
    }

    const planBlock = document.getElementById('plan');
    const PLAN = JSON.parse(await unpack(planBlock.textContent));
    planBlock.remove(); // Frees its text
    document.getElementById('blank').remove();
    const P = PLAN, T = P.theme;

    // A substituted font is scaled to the sample's width: the layout has DirectWrite's widths
    // Checked after the first drawing: measuring costs as much
    for (const key in T.fonts) { const m = T.fonts[key]; m.family = '"' + m.face + '", ' + m.generic; m.fit = 1; }
    requestAnimationFrame(() => setTimeout(function fitFonts() {
        const ctx = document.createElement('canvas').getContext('2d'), fits = new Map(), missing = new Set(); // fits is by face and weight
        for (const key in T.fonts) {
            const m = T.fonts[key], css = m.weight + ' 100px ' + m.family;
            if (!fits.has(css)) {
                ctx.font = css;
                const here = ctx.measureText(T.fontSample).width / 100;
                fits.set(css, here > 0 && Math.abs(here / m.sample - 1) > 0.02 ? m.sample / here : 1);
            }
            m.fit = fits.get(css);
            if (m.fit !== 1) missing.add(m.face);
        }
        if (missing.size === 0) return;
        fontScale = -1; // Fonts and their measured widths are made again
        invalidate();
        const note = document.createElement('div');
        note.className = 'fonts';
        note.title = 'Click to close';
        note.textContent = 'Not installed on this computer: ' + [...missing].join(', ') + '. The texts are drawn in a substitute font, sized to fit.';
        Object.assign(note.style, { background: T.tipBack, borderColor: T.tipBorder, color: T.text });
        note.onclick = () => note.remove();
        document.body.appendChild(note);
    }));
    const fontCss = (key, px) => { const m = T.fonts[key]; return m.weight + ' ' + px * m.fit + 'px ' + m.family; };

    // ------------------------------------------------------------------ Measures (DiagramLayout, DiagramContent)

    const CostLabelHeight = 17, StatLineHeight = 15, IconSize = 32, NameGap = 5, NodePad = 2, LineHeight = 15,
        ColumnGap = 26, TopPad = 18, LeftPad = 6, MinAxisDistance = 128, MinRowHeight = 96, RowGap = 14, ArrowGap = 10, ArrowStub = 12, ChildStub = 6,
        LabelInset = 3, LabelAbove = 5, LabelBelow = 12, LabelLine = 13, ToggleSize = 15, LineAir = 4;
    const headLength = w => Math.max(6, 4 + w), headHalf = w => Math.max(3.5, 2.5 + w * 0.6);
    const LabelRoom = IconSize + 2 * ArrowGap + headLength(7) + ArrowStub + LabelInset + 6;
    const HiddenGap = 2, HiddenRoom = count => count * ToggleSize + (count - 1) * HiddenGap + 2 * LineAir; // DiagramLayout.HiddenRoom
    const HiddenJunction = ToggleSize / 2 + 4 + LineAir;
    // DiagramLayout.LabelsWidth
    const labelsWidth = f => Math.max(f.rowsWidth || 0, f.read != null ? f.readWidth : 0, f.size ? f.sizeWidth : 0);
    const Padding = 8, HeaderTop = 1, HeaderBottom = 7, HeaderLeft = 4, HeaderLine = 13, BlockGap = 10,
        FigureLine = 18, FigureBelow = 6, FigureIcon = 16, FigureGap = 14, FigureIconGap = 6;
    const Modes = ['cost', 'duration', 'cpu', 'io'];
    const ShareMinPct = 2, FrameFrom = 0.1, FlashMs = 1000, NodeOverhang = 6, StatementNode = -1;

    // DiagramLayout.RoundHalfUp and .NET's Math.Round
    function roundHalfUp(x) { const f = Math.floor(x); return x - f >= 0.5 ? f + 1 : f; }
    function roundEven(x) { const f = Math.floor(x), d = x - f; return d > 0.5 ? f + 1 : d < 0.5 ? f : (f % 2 === 0 ? f : f + 1); }

    // ------------------------------------------------------------------ Layout (DiagramLayout)

    // The statement's node has op null
    class Node {
        constructor(block, op, d) { this.block = block; this.op = op; this.d = d; this.parent = null; this.children = []; this.column = 0; this.row = 0; this.left = 0; this.top = 0; }
        get isStatement() { return this.op === null; }
        get stub() { return !!this.d.stub; }
        get iconLeft() { return this.left + (this.d.width - IconSize) / 2; }
        get iconTop() { return this.top + NodePad; }
        get iconRight() { return this.iconLeft + IconSize; }
        get iconCenterY() { return this.top + NodePad + IconSize / 2; }
        get centerX() { return this.left + this.d.width / 2; }
        get boxLeft() { return this.left; }
        get boxRight() { return this.left + this.d.width; }
        get boxTop() { return this.top - CostLabelHeight; }
        get boxBottom() { const d = this.d; return this.top + ((d.statLines | 0) > 0 ? d.height + StatLineHeight * d.statLines : d.height + 2); }
        // DiagramNode.Covers
        covers(left, top, right, bottom) {
            const d = this.d;
            const meets = (l, t, r, b) => left < r && right > l && top < b && bottom > t;
            const namesTop = this.top + NodePad + IconSize + NameGap;
            let upperRight = Math.max(Math.max(this.iconRight, this.centerX + 30), d.toggle ? this.iconRight + 10 + ToggleSize : 0);
            if (d.beside) upperRight = Math.max(upperRight, this.iconRight + d.beside);
            return meets(Math.min(this.iconLeft, this.centerX - 30), this.boxTop, upperRight, namesTop)
                || meets(this.left, namesTop, this.left + d.width, this.top + d.height)
                || meets(this.centerX - d.wide / 2, this.top + d.height, this.centerX + d.wide / 2, this.boxBottom);
        }
    }

    // From a node to its parent; f is its figures
    class Arrow {
        constructor(child, parent, f) { this.child = child; this.parent = parent; this.f = f; this.weight = f.weight; this.toggle = null; this.headCovered = false; this.hidden = null; this.hiddenAt = null; }
        get labelRight() { return this.endX - LabelInset; }
        get readLabelBaseline() { return this.endY - this.half - LabelAbove; }
        get rowsLabelBaseline() { return this.readLabelBaseline - (this.f.read != null ? LabelLine : 0); }
        get sizeLabelBaseline() { return this.endY + this.half + LabelBelow; }
    }

    // An estimated plan has only the first
    const figuresOf = (op, estimated) => op.arrow[estimated ? 1 : 0] || op.arrow[0];

    // DiagramLayout.Layout
    // Nodes are kept for the next layout; hidden operators go to node.passed
    function layout(b, estimated) {
        const ops = b.d.ops;
        const stmt = b.statementNode;
        stmt.parent = null; stmt.children = [];
        // Pre-order on its own stack: a plan thousands deep overflows the browser's
        const all = [stmt], pending = [];
        for (let i = b.d.roots.length - 1; i >= 0; i--) pending.push([stmt, ops[b.d.roots[i]]]);
        while (pending.length > 0) {
            const [parent, op, passed] = pending.pop(), folded = b.folded.has(op.id) && !!op.stub;
            if (!folded && op.children.length === 1 && b.hidden.has(op.id)) {
                const h = b.opNodes[op.index] || (b.opNodes[op.index] = new Node(b, op, op.node));
                pending.push([parent, ops[op.children[0]], (passed || []).concat([h])]);
                continue;
            }
            const n = folded ? b.stubNodes[op.index] || (b.stubNodes[op.index] = new Node(b, op, op.stub))
                : b.opNodes[op.index] || (b.opNodes[op.index] = new Node(b, op, op.node));
            n.parent = parent; n.children = []; n.passed = passed || null;
            parent.children.push(n);
            all.push(n);
            if (!folded) for (let i = op.children.length - 1; i >= 0; i--) pending.push([n, ops[op.children[i]]]);
        }
        const result = { block: b, statementNode: stmt, nodes: all, arrows: null, width: 0, height: 0 };
        place(result, stmt, all, estimated);
        result.arrows = arrows(b, stmt, all, estimated);
        // Both by NodeId
        result.byId = new Map(); result.stubs = new Map();
        for (const n of all) if (n.op) { if (n.stub) result.stubs.set(n.op.id, n); else if (!result.byId.has(n.op.id)) result.byId.set(n.op.id, n); }
        return result;
    }

    // DiagramLayout.Place
    function place(result, stmt, all, estimated) {
        const nextFree = [], halfW = [], labelRoom = [], inCol = []; // inCol comes out sorted by row
        let maxRow = 0, maxCol = 0;
        // A node takes its first child's row, the next children go below; frames replace the recursion
        const frames = [];
        function enter(t, col, minRow) {
            while (nextFree.length <= col) { nextFree.push(0); halfW.push(0); labelRoom.push(0); inCol.push([]); }
            frames.push({ t: t, col: col, row: Math.max(minRow, nextFree[col]), k: 0, prev: 0 });
        }
        enter(stmt, 0, 0);
        let childRow = 0; // Row of the child just placed
        while (frames.length > 0) {
            const f = frames[frames.length - 1], kids = f.t.children;
            if (f.k === 1) f.row = f.prev = childRow;
            else if (f.k > 1) f.prev = childRow;
            if (f.k < kids.length) { enter(kids[f.k], f.col + 1, f.k === 0 ? f.row : f.prev + 1); f.k++; continue; }
            frames.pop();
            cell(f.t, f.col, f.row);
            childRow = f.row;
        }
        function cell(t, col, row) {
            t.column = col;
            t.row = row;
            inCol[col].push(t);
            nextFree[col] = row + 1;
            halfW[col] = Math.max(halfW[col], t.d.wide / 2);
            const f = t.op === null ? null : figuresOf(t.op, estimated);
            if (f && f.read != null) labelRoom[col] = Math.max(labelRoom[col], LabelRoom + f.readWidth);
            // Labels and glyphs of an arrow past hidden operators
            if (f && t.passed)
                labelRoom[col] = Math.max(labelRoom[col], LabelRoom + HiddenRoom(t.passed.length) + labelsWidth(f) + (t.parent.children.length > 1 ? HiddenJunction : 0));
            if (row > maxRow) maxRow = row;
            if (col > maxCol) maxCol = col;
        }
        const room = besideRoom(all, inCol, estimated);
        const axis = new Array(maxCol + 1);
        for (let col = 0; col <= maxCol; col++)
            axis[col] = col === 0 ? LeftPad + halfW[0] : axis[col - 1] + Math.max(Math.max(Math.max(MinAxisDistance, labelRoom[col]), room[col]),
                halfW[col - 1] + ColumnGap + halfW[col]);
        result.width = Math.ceil(axis[maxCol] + halfW[maxCol] + LeftPad);
        const rowHeights = new Array(maxRow + 1).fill(0), rowTops = [0]; // The last top is the canvas' end
        for (const t of all) rowHeights[t.row] = Math.max(rowHeights[t.row], Math.max(MinRowHeight, TopPad + t.d.height + StatLineHeight * (t.d.statLines | 0) + RowGap));
        for (let row = 0; row <= maxRow; row++) rowTops.push(rowTops[row] + rowHeights[row]);
        result.height = Math.ceil(rowTops[maxRow + 1]);
        for (const t of all) {
            t.left = roundHalfUp(axis[t.column] - t.d.width / 2);
            t.top = roundHalfUp(rowTops[t.row] + TopPad);
        }
    }

    // DiagramLayout.BesideRoom
    function besideRoom(all, inCol, estimated) {
        const room = new Array(inCol.length).fill(0);
        if (!all.some(n => n.d.beside > 0)) return room;
        for (const p of all) {
            const col = inCol[p.column];
            for (const ch of p.children) {
                if (ch.row === p.row) continue;
                let descent = -1, label = -1;
                for (let i = firstAtRow(col, p.row + 1); i < col.length && col[i].row <= ch.row; i++) {
                    const o = col[i];
                    if (!(o.d.beside > 0)) continue;
                    if (descent < 0) {
                        let right = IconSize / 2 + ArrowGap + ChildStub;
                        const cc = inCol[ch.column];
                        for (let k = firstAtRow(cc, p.row); k < cc.length && cc[k].row < ch.row; k++) right = Math.max(right, cc[k].d.width / 2 + 6);
                        descent = right + ArrowStub;
                    }
                    let need = descent;
                    if (o.row === ch.row) {
                        if (label < 0) label = labelsWidth(figuresOf(ch.op, estimated));
                        need = Math.max(need, IconSize / 2 + ArrowGap + LabelInset + label + 6);
                    }
                    room[ch.column] = Math.max(room[ch.column], IconSize / 2 + o.d.beside + 4 + headHalf(7) + need);
                }
            }
        }
        return room;
    }

    // DiagramLayout.Arrows
    function arrows(b, stmt, all, estimated) {
        const byIndex = new Map(); // No stubs; not by NodeId, a malformed plan may repeat one
        for (const n of all) if (n.op && !n.stub) byIndex.set(n.op.index, n);
        const byCol = new Map();
        for (const n of all) { let l = byCol.get(n.column); if (!l) byCol.set(n.column, l = []); l.push(n); }
        for (const l of byCol.values()) l.sort((x, y) => x.row - y.row); // Stable sort: ties stay in pre-order
        const list = [...byIndex.values()].sort((x, y) => x.op.id - y.op.id).concat(all.filter(n => n.stub)); // Stable sort
        const result = [];
        for (const child of list) {
            const op = child.op;
            let up = op.parent; // Past the hidden operators
            for (let i = 0; child.passed && i < child.passed.length && up >= 0; i++) up = b.d.ops[up].parent;
            const parent = up >= 0 ? (byIndex.get(up) || null) : stmt;
            if (!parent) continue;
            const a = new Arrow(child, parent, figuresOf(op, estimated));
            a.hidden = child.passed;
            result.push(a);
        }
        let heaviest = 0;
        for (const a of result) heaviest = Math.max(heaviest, a.weight);
        for (const a of result) {
            a.strokeWidth = strokeWidth(a.weight, heaviest);
            route(a, byCol);
        }
        placeToggles(result, byCol);
        const ordered = result.slice().sort((x, y) => x.weight - y.weight); // Stable sort
        const tipKey = a => roundEven(a.tipX * 100) / 100 + ',' + roundEven(a.tipY * 100) / 100;
        const lastAtTip = new Map();
        for (const a of ordered) lastAtTip.set(tipKey(a), a);
        for (const a of ordered) a.headCovered = lastAtTip.get(tipKey(a)) !== a;
        return ordered;
    }

    function strokeWidth(rows, maxRows) {
        if (!(maxRows > 1) || !(rows > 1)) return 1;
        const t = Math.log(rows + 1) / Math.log(maxRows + 1);
        return roundHalfUp(Math.min(7, Math.max(1, 1 + 6 * t * t)));
    }

    function headRim(w, width) {
        const len = headLength(w), half = headHalf(w), side = Math.sqrt(len * len + half * half);
        return { corner: width * side / len, tip: width * side / half };
    }

    // DiagramLayout.Route
    function route(a, byCol) {
        a.tipX = a.parent.iconRight + ArrowGap;
        a.shaftStart = a.tipX + headLength(a.strokeWidth);
        a.endX = a.child.iconLeft - ArrowGap;
        a.tipY = a.parent.iconCenterY;
        a.endY = a.child.iconCenterY;
        if (Math.abs(a.tipY - a.endY) < 0.5) a.endY = a.tipY;
        a.half = a.strokeWidth / 2;
        a.lower = a.endY > a.tipY + 0.5;
        a.bendStart = a.bendEnd = a.shaftStart;
        if (!a.lower) { a.points = [[a.endX, a.endY], [a.shaftStart, a.tipY]]; placeHidden(a); return; }
        const c = corridor(a, byCol), left = c[0], right = c[1];
        let bendStart = Math.min(a.shaftStart + ArrowStub, right - 2);
        if (bendStart < left) bendStart = Math.min(left, right - 2);
        if (bendStart < a.shaftStart + 2) bendStart = Math.min(a.shaftStart + 2, a.endX - ChildStub);
        const run = Math.min(a.endY - a.tipY, Math.max(0, right - bendStart));
        let bendEnd = bendStart + run;
        let labelWidth = a.f.rowsWidth;
        if (a.f.read != null) labelWidth = Math.max(labelWidth, a.f.readWidth);
        if (a.hidden && a.f.size) labelWidth = Math.max(labelWidth, a.f.sizeWidth);
        const needBendEnd = a.endX - LabelInset - labelWidth - 6 - (a.hidden ? HiddenRoom(a.hidden.length) : 0);
        if (bendEnd > needBendEnd) bendEnd = Math.max(bendStart, needBendEnd);
        a.bendStart = bendStart;
        a.bendEnd = bendEnd;
        a.points = [[a.endX, a.endY], [bendEnd, a.endY], [bendStart, a.tipY], [a.shaftStart, a.tipY]];
        placeHidden(a);
    }

    // DiagramLayout.PlaceHidden
    function placeHidden(a) {
        if (!a.hidden) return;
        const step = ToggleSize + HiddenGap, n = a.hidden.length, glyphs = n * ToggleSize + (n - 1) * HiddenGap;
        const left = a.endX - LabelInset - labelsWidth(a.f) - LineAir - glyphs;
        const start = (a.lower ? a.bendEnd : a.shaftStart) + LineAir;
        const top = a.endY - a.half - LineAir - glyphs; // Top of the first glyph on the descent
        if (left < start && a.lower && top >= a.tipY + a.half + LineAir) {
            const slope = (a.bendEnd - a.bendStart) / (a.endY - a.tipY);
            a.hiddenAt = [a.bendStart + (top + ToggleSize / 2 - a.tipY) * slope - ToggleSize / 2, top];
            a.hiddenStep = [step * slope, step];
            return;
        }
        const past = !a.lower && a.parent.children.length > 1 ? a.shaftStart + ArrowStub + HiddenJunction : start;
        a.hiddenAt = [Math.max(start, Math.min(past, left)), a.endY - ToggleSize / 2];
        a.hiddenStep = [step, 0];
    }

    // DiagramLayout.Corridor
    function corridor(a, byCol) {
        const yTop = a.tipY + 0.5, yBottom = a.endY - 0.5;
        let left = a.shaftStart + 2, right = a.endX - ChildStub;
        const cols = a.parent.column === a.child.column ? [a.parent.column] : [a.parent.column, a.child.column];
        for (const c of cols) {
            const colArr = byCol.get(c);
            if (!colArr) continue;
            for (let ci = firstAtRow(colArr, a.parent.row); ci < colArr.length && colArr[ci].row <= a.child.row; ci++) {
                const o = colArr[ci];
                if (o === a.parent || o === a.child) continue;
                if (o.boxBottom <= yTop || o.boxTop >= yBottom) continue;
                if (o.boxLeft >= a.parent.iconRight) right = Math.min(right, o.boxLeft - 6);
                else if (o.boxRight <= a.child.iconLeft) left = Math.max(left, Math.max(o.boxRight + 4, o.iconRight + (o.d.beside || 0) + 4 + a.half));
            }
        }
        return [left, right];
    }

    function firstAtRow(col, row) {
        let lo = 0, hi = col.length;
        while (lo < hi) { const mid = (lo + hi) >> 1; if (col[mid].row < row) lo = mid + 1; else hi = mid; }
        return lo;
    }

    // DiagramLayout.PlaceToggles
    function placeToggles(list, byCol) {
        const gap = 3, step = 2;
        const placed = [];
        const overColumn = new Map();
        for (const a of list)
            for (let c = Math.min(a.parent.column, a.child.column); c <= Math.max(a.parent.column, a.child.column); c++) {
                let l = overColumn.get(c);
                if (!l) overColumn.set(c, l = []);
                l.push(a);
            }
        const meets = (l, t, r, b, x0, y0, x1, y1) => l < x1 && r > x0 && t < y1 && b > y0;
        let nearNodes = [], nearArrows = new Set(), parent = null;
        function free(l, t) {
            const r = l + ToggleSize, b = t + ToggleSize;
            for (const p of placed)
                if (meets(l - gap, t - gap, r + gap, b + gap, p[0], p[1], p[0] + ToggleSize, p[1] + ToggleSize)) return false;
            for (const n of nearNodes)
                if (n.covers(l, t, r, b)) return false;
            for (const o of nearArrows) {
                const f = o.f;
                if (f.rowsWidth > 0 && meets(l, t, r, b, o.labelRight - f.rowsWidth, o.rowsLabelBaseline - 11, o.labelRight, o.rowsLabelBaseline + 3)) return false;
                if (f.readWidth > 0 && meets(l, t, r, b, o.labelRight - f.readWidth, o.readLabelBaseline - 11, o.labelRight, o.readLabelBaseline + 3)) return false;
                if (f.sizeWidth > 0 && meets(l, t, r, b, o.labelRight - f.sizeWidth, o.sizeLabelBaseline - 11, o.labelRight, o.sizeLabelBaseline + 3)) return false;
                for (let k = 0; o.hidden && k < o.hidden.length; k++) {
                    const h = hiddenRect(o, k);
                    if (meets(l - gap, t - gap, r + gap, b + gap, h[0], h[1], h[0] + ToggleSize, h[1] + ToggleSize)) return false;
                }
                if (o.parent === parent) continue;
                const reach = o.half + 1;
                for (let i = 0; i < o.points.length; i++) {
                    const p0 = o.points[i], p1 = i + 1 < o.points.length ? o.points[i + 1] : [o.tipX, o.tipY];
                    if (segmentMeets(p0, p1, l - reach, t - reach, r + reach, b + reach)) return false;
                }
            }
            return true;
        }
        const lineX = (a, y) => a.bendStart + (a.bendEnd - a.bendStart) * (y - a.tipY) / (a.endY - a.tipY);
        const leftOf = (a, top) => lineX(a, top) - a.half - 1 - LineAir - ToggleSize;
        const rightOf = (a, top) => lineX(a, top + ToggleSize) + a.half + 1 + LineAir;
        function near(of, first, last) {
            nearNodes = []; nearArrows = new Set(); parent = of;
            for (let c = of.column; c <= of.column + 1; c++) {
                const nodes = byCol.get(c);
                if (nodes) for (const n of nodes) if (n.boxBottom > first && n.boxTop < last + ToggleSize) nearNodes.push(n);
                const over = overColumn.get(c);
                if (over) for (const o of over)
                    if (Math.max(o.tipY, o.endY) + 20 > first && Math.min(o.tipY, o.endY) - 20 < last + ToggleSize) nearArrows.add(o);
            }
        }
        const groups = new Map();
        for (const a of list) if (a.lower && a.child.d.toggle) { let g = groups.get(a.parent); if (!g) groups.set(a.parent, g = []); g.push(a); }
        const ordered = [...groups.entries()].sort((x, y) => x[0].column - y[0].column || x[0].row - y[0].row);
        for (const [key, group] of ordered) {
            const arr = group.slice().sort((x, y) => x.endY - y.endY);
            const top0 = Math.max(arr[0].tipY + arr[0].half, key.boxBottom) + 1;
            let left0 = Infinity, last = -Infinity;
            for (const x of arr) { left0 = Math.min(left0, leftOf(x, top0)); last = Math.max(last, x.endY); }
            near(key, top0, last);
            let stacked = true;
            for (let i = 0; i < arr.length && stacked; i++) {
                const top = top0 + i * (ToggleSize + gap);
                stacked = top + ToggleSize <= arr[i].endY - arr[i].half - gap && free(left0, top);
            }
            if (stacked) {
                for (let i = 0; i < arr.length; i++) { arr[i].toggle = [left0, top0 + i * (ToggleSize + gap)]; placed.push(arr[i].toggle); }
                continue;
            }
            for (const a of arr) {
                const first = top0, lastTop = a.endY - a.half - gap - ToggleSize;
                for (let top = first; top <= lastTop; top += step) {
                    let left = leftOf(a, top);
                    if (!free(left, top)) left = rightOf(a, top);
                    if (!free(left, top)) continue;
                    a.toggle = [left, top];
                    placed.push(a.toggle);
                    break;
                }
            }
        }
    }

    // DiagramLayout.SegmentMeets (Liang-Barsky)
    function segmentMeets(p0, p1, l, t, r, b) {
        const dx = p1[0] - p0[0], dy = p1[1] - p0[1];
        let t0 = 0, t1 = 1;
        function clip(p, q) {
            if (p === 0) return q >= 0;
            const u = q / p;
            if (p < 0) { if (u > t1) return false; if (u > t0) t0 = u; }
            else { if (u < t0) return false; if (u < t1) t1 = u; }
            return true;
        }
        return clip(-dx, p0[0] - l) && clip(dx, r - p0[0]) && clip(-dy, p0[1] - t) && clip(dy, b - p0[1]);
    }

    // ------------------------------------------------------------------ Content (DiagramContent)

    let costMode = P.costMode, arrowMode = P.arrowMode, cumulative = P.cumulative;
    const estimatedArrows = () => P.actual && arrowMode === 'estimatedRows';

    // A figure's tooltip as a node's (buildTip); tip: its line in #tips, null for none
    function figureNode(tip) { return tip == null ? null : { d: { tip: tip }, block: { d: { ops: [] } } }; }

    // Laid out when first needed, sized from PLAN until then: statements out of view cost nothing
    const blocks = P.statements.map(d => {
        const b = {
            d: d, folded: new Set(d.folded), hidden: new Set(), opNodes: [], stubNodes: [], laid: null, top: 0, canvasTop: 0, bottom: 0,
            get layout() { return this.laid || (this.laid = layout(this, estimatedArrows())); },
            get width() { return this.laid ? this.laid.width : d.size[0]; },
            get height() { return this.laid ? this.laid.height : d.size[1]; }
        };
        d.ops.forEach((op, i) => { op.index = i; });
        b.statementNode = new Node(b, null, d.node);
        b.headerColours = d.header.map(h => parse(h[1]));
        b.figureTips = d.figures.map(f => figureNode(f[2]));
        // PlanStatement.Operator: the first one with the NodeId
        b.opById = new Map();
        for (const op of d.ops) if (!b.opById.has(op.id)) b.opById.set(op.id, op);
        return b;
    });
    const blockByIndex = new Map(blocks.map(b => [b.d.index, b]));
    let contentWidth = 0, contentHeight = 0;

    // DiagramContent.Block.FiguresHeight
    const figuresHeight = b => b.d.figures.length ? FigureLine + FigureBelow : 0;

    function restack() {
        let y = Padding, width = 0;
        for (const b of blocks) {
            b.top = y;
            b.canvasTop = y + HeaderTop + figuresHeight(b) + b.d.header.length * (HeaderLine + 1) + HeaderBottom;
            b.bottom = b.canvasTop + b.height;
            width = Math.max(width, Math.max(b.d.headerWidth, b.width));
            y = b.bottom + BlockGap;
        }
        contentWidth = Padding + width + Padding;
        contentHeight = blocks.length === 0 ? 0 : y - BlockGap + Padding;
        space.style.width = Math.ceil(contentWidth) + 'px';
        space.style.height = Math.ceil(contentHeight) + 'px';
    }

    // DiagramContent.Relayout
    const relayout = b => {
        b.laid = layout(b, estimatedArrows());
        const passing = b.laid.arrows.filter(a => a.hidden && a.child.stub);
        if (passing.length > 0) {
            for (const a of passing) { b.folded.delete(a.child.op.id); b.folded.add(a.hidden[0].op.id); }
            b.laid = layout(b, estimatedArrows());
        }
        if (b.hidden.size > 0) b.hidden = new Set(b.laid.arrows.flatMap(a => a.hidden || []).map(n => n.op.id));
    };

    // StatementLayout.VisibleNodeOf: its own node, else the outermost stub over it
    function nodeOf(b, nodeId) {
        if (nodeId === StatementNode) return b.layout.statementNode;
        const op = b.opById.get(nodeId);
        if (!op) return null;
        const own = b.layout.byId.get(op.id);
        if (own) return own;
        let outermost = null;
        for (let a = op; a; a = a.parent >= 0 ? b.d.ops[a.parent] : null) { const s = b.layout.stubs.get(a.id); if (s) outermost = s; }
        return outermost;
    }

    // ------------------------------------------------------------------ Colours

    // CSS to [r, g, b, a], 0..255
    function parse(css) {
        if (css[0] === '#') { const v = parseInt(css.slice(1), 16); return [(v >> 16) & 255, (v >> 8) & 255, v & 255, 255]; }
        const m = css.match(/[\d.]+/g).map(Number);
        return [m[0], m[1], m[2], Math.round((m.length > 3 ? m[3] : 1) * 255)];
    }
    const C = {};
    for (const k in T) if (typeof T[k] === 'string' && (T[k][0] === '#' || T[k].startsWith('rgba'))) C[k] = parse(T[k]);
    const divergence = T.divergence.map(parse), divergenceEdge = T.divergenceEdge.map(parse);
    // Cached: every node, arrow and text asks for it
    const cssOf = new Map();
    function css(c) {
        const key = ((c[0] << 24) | (c[1] << 16) | (c[2] << 8) | c[3]) >>> 0;
        let s = cssOf.get(key);
        if (s === undefined) cssOf.set(key, s = c[3] === 255 ? 'rgb(' + c[0] + ',' + c[1] + ',' + c[2] + ')' : 'rgba(' + c[0] + ',' + c[1] + ',' + c[2] + ',' + (c[3] / 255) + ')');
        return s;
    }
    // DiagramView.Fade
    const fade = (c, notRun) => notRun ? [c[0], c[1], c[2], roundEven(c[3] * T.notRun)] : c;
    const tinted = part => part != null && part * 100 >= ShareMinPct;
    // DiagramView.Tint
    function tint(kind, part) {
        const bar = T.bars[kind];
        if (!tinted(part) || !bar) return null;
        const f = roundEven(Math.sqrt(Math.min(1, part)) * 64) / 64, back = C.back;
        const mix = (from, to) => roundEven(from + (to - from) * f);
        return [mix(back[0], bar[0]), mix(back[1], bar[1]), mix(back[2], bar[2]), 255];
    }
    const kindOf = mode => mode === 'duration' ? 'duration' : mode === 'cpu' ? 'cpu' : mode === 'io' ? 'reads' : 'cost';
    const outline = c => [Math.floor(c[0] * 4 / 5), Math.floor(c[1] * 4 / 5), Math.floor(c[2] * 4 / 5), c[3]];
    const effectiveMode = () => P.actual ? costMode : 'cost'; // An estimated plan has only the cost

    // ------------------------------------------------------------------ Pictures

    const pictures = new Map();
    function picture(uri) {
        if (!uri) return null;
        let img = pictures.get(uri);
        if (!img) { img = new Image(); img.onload = invalidate; img.src = uri; pictures.set(uri, img); }
        return img.complete && img.naturalWidth > 0 ? img : null;
    }

    // ------------------------------------------------------------------ Painting (DiagramView.PaintArea)

    // #view scrolls, the canvas sticks to its top left corner
    const view = document.getElementById('view'), space = document.getElementById('space'), canvas = document.getElementById('canvas'), ctx = canvas.getContext('2d');
    let S = 1, originX = 0, originY = 0, viewW = 0, viewH = 0, ox = 0, oy = 0;
    let selStatement = -1, selNode = -1, hotToggle = null, flash = null, painting = false;

    function invalidate() {
        if (painting) return;
        painting = true;
        requestAnimationFrame(() => { painting = false; paint(); });
    }

    function resize() {
        S = window.devicePixelRatio || 1;
        viewW = view.clientWidth;
        viewH = view.clientHeight;
        canvas.style.width = viewW + 'px';
        canvas.style.height = viewH + 'px';
        canvas.width = Math.max(1, Math.round(viewW * S));
        canvas.height = Math.max(1, Math.round(viewH * S));
        paint();
    }

    const snap = v => Math.floor(v + 0.5);
    const devX = x => snap((ox + x) * S) + originX;
    const devY = y => snap((oy + y) * S) + originY;
    const textX = cdx => roundEven(cdx * 64) / 64 + originX;
    const devXf = x => textX((ox + x) * S);
    const identity = () => ctx.setTransform(1, 0, 0, 1, 0, 0);
    const diagram = () => ctx.setTransform(S, 0, 0, S, originX + ox * S, originY + oy * S);

    // ---- Text: measured at the drawn size, baselines on whole device pixels as in DiagramView
    const fonts = new Map(), widths = new Map();
    let fontScale = -1;
    function font(key) {
        if (fontScale !== S) { fonts.clear(); widths.clear(); fontScale = S; }
        let f = fonts.get(key);
        if (!f) {
            const m = T.fonts[key], px = m.px * S;
            f = { key: key, css: fontCss(key, px), asc: m.ascent * px, desc: m.descent * px, cap: m.cap * px };
            fonts.set(key, f);
        }
        return f;
    }
    function deviceWidth(text, f) {
        if (!text) return 0;
        let cache = widths.get(f.key);
        if (!cache) widths.set(f.key, cache = new Map());
        let w = cache.get(text);
        if (w === undefined) { ctx.font = f.css; w = ctx.measureText(text).width; cache.set(text, w); }
        return w;
    }
    const W = (text, key) => deviceWidth(text, font(key)) / S;
    const baseline = (f, top, lineH) => { const asc = roundEven(f.asc); return devY(top) + Math.floor((lineH * S - (asc + roundEven(f.desc))) / 2) + asc; };

    const texts = [];
    function drawText(text, key, colour, x, top, lineH) {
        if (!text) return;
        const f = font(key);
        texts.push([text, f, colour, devXf(x), baseline(f, top, lineH), false]);
    }
    function drawCentred(text, key, colour, cx, top, lineH) {
        if (!text) return;
        drawText(text, key, colour, cx - W(text, key) / 2, top, lineH);
    }
    // Arrow label: right aligned, with a halo
    function label(text, key, colour, right, base, notRun) {
        if (!text) return;
        const f = font(key);
        texts.push([text, f, fade(colour, notRun), textX((ox + right) * S - deviceWidth(text, f)), devY(base), true]);
    }
    // Font and colour are set only when they change: setting costs as much as a short text
    function flushText() {
        identity();
        ctx.textBaseline = 'alphabetic';
        ctx.textAlign = 'left';
        ctx.strokeStyle = css(C.halo);
        ctx.lineWidth = 2.5;
        ctx.lineJoin = 'round';
        let font = null, fill = null;
        for (const t of texts) {
            if (t[1].css !== font) ctx.font = font = t[1].css;
            if (t[5]) ctx.strokeText(t[0], t[3], t[4]);
            const colour = css(t[2]);
            if (colour !== fill) ctx.fillStyle = fill = colour;
            ctx.fillText(t[0], t[3], t[4]);
        }
        texts.length = 0;
    }

    // ---- Shapes
    function roundedPath(x, y, w, h, radius) {
        ctx.beginPath();
        const d = Math.min(radius * 2, Math.min(w, h));
        if (d <= 0) { ctx.rect(x, y, w, h); return; }
        const k = d / 2;
        ctx.arc(x + k, y + k, k, Math.PI, 1.5 * Math.PI);
        ctx.arc(x + w - k, y + k, k, 1.5 * Math.PI, 2 * Math.PI);
        ctx.arc(x + w - k, y + h - k, k, 0, 0.5 * Math.PI);
        ctx.arc(x + k, y + h - k, k, 0.5 * Math.PI, Math.PI);
        ctx.closePath();
    }
    function fillRounded(colour, r, radius) { roundedPath(r[0], r[1], r[2], r[3], radius); ctx.fillStyle = css(colour); ctx.fill(); }
    function strokeRounded(colour, width, r, radius, dashed) {
        roundedPath(r[0], r[1], r[2], r[3], radius);
        ctx.strokeStyle = css(colour); ctx.lineWidth = width; ctx.lineJoin = 'round'; ctx.lineCap = 'butt';
        ctx.setLineDash(dashed ? [3 * width, width] : []);
        ctx.stroke();
        ctx.setLineDash([]);
    }

    // Scaled once per size, then copied on whole device pixels
    function drawImage(img, x, y, w, h, faded) {
        if (!img) return;
        const dw = roundEven(w * S), dh = roundEven(h * S);
        if (dw <= 0 || dh <= 0) return;
        const sizes = img.scaled || (img.scaled = new Map()), key = dw * 65536 + dh;
        let scaled = sizes.get(key);
        if (!scaled) {
            scaled = document.createElement('canvas');
            scaled.width = dw; scaled.height = dh;
            const g = scaled.getContext('2d');
            g.imageSmoothingEnabled = true;
            g.imageSmoothingQuality = 'high';
            g.drawImage(img, 0, 0, dw, dh);
            sizes.set(key, scaled);
        }
        identity();
        ctx.globalAlpha = faded ? T.notRun : 1;
        ctx.drawImage(scaled, devX(x), devY(y));
        ctx.globalAlpha = 1;
        diagram();
    }

    // ---- Coloured backgrounds of node texts, drawn over the arrows
    const spans = [];
    const span = (colour, box, radius, framed) => spans.push([colour, box, radius, framed]);
    function drawSpans() {
        if (spans.length === 0) return;
        identity();
        const dx = ox * S + originX, dy = oy * S + originY;
        for (const s of spans) {
            const box = s[1];
            const l = snap(box[0] * S + dx), t = snap(box[1] * S + dy), r = snap((box[0] + box[2]) * S + dx), b = snap((box[1] + box[3]) * S + dy);
            const radius = roundEven(s[2] * S);
            fillRounded(s[0], [l, t, r - l, b - t], radius);
            if (s[3] && r - l > 1 && b - t > 1) strokeRounded(outline(s[0]), 1, [l + 0.5, t + 0.5, r - l - 1, b - t - 1], radius);
        }
        spans.length = 0;
        diagram();
    }
    // DiagramView.SpanBox
    function spanBox(key, left, width, top, lineH, height) {
        const f = font(key);
        const h = height != null ? roundEven(height * S) : Math.min(roundEven(f.asc) + roundEven(f.desc), Math.floor(lineH * S) - 2);
        const boxTop = baseline(f, top, lineH) - roundEven((h + f.cap) / 2);
        return [left, (boxTop - originY) / S - oy, width, h / S];
    }

    const labelTop = n => n.top - CostLabelHeight - 2;
    const toggleRect = n => [n.iconRight + 10, labelTop(n), ToggleSize, ToggleSize];
    const arrowToggleRect = a => [a.toggle[0], a.toggle[1], ToggleSize, ToggleSize];
    // DiagramArrow.HiddenGlyph
    const hiddenRect = (a, k) => [a.hiddenAt[0] + k * a.hiddenStep[0], a.hiddenAt[1] + k * a.hiddenStep[1], ToggleSize, ToggleSize];
    function hiddenRectOf(b, n) {
        for (const a of b.layout.arrows) { const k = a.hidden ? a.hidden.indexOf(n) : -1; if (k >= 0) return hiddenRect(a, k); }
        return null;
    }
    const iconFrame = n => [n.iconLeft - 4, n.iconTop - 3, IconSize + 8, IconSize + 6];
    function nodeFrame(n) {
        const below = StatLineHeight * (n.d.statLines | 0);
        const padX = roundHalfUp(6 + n.d.width * 0.05), padY = 6;
        const top = n.top - CostLabelHeight - padY;
        return [n.left - padX, top, n.d.width + 2 * padX, n.top + n.d.height + below + padY - top];
    }

    function paint() {
        identity();
        ctx.fillStyle = css(C.back);
        ctx.fillRect(0, 0, canvas.width, canvas.height);
        originX = -Math.round(view.scrollLeft * S);
        originY = -Math.round(view.scrollTop * S);
        ox = oy = 0;
        const vis = { left: -originX / S, top: -originY / S, right: (canvas.width - originX) / S, bottom: (canvas.height - originY) / S };
        const mode = effectiveMode(), m = Modes.indexOf(mode);
        for (const b of blocks) {
            if (b.top > vis.bottom || b.bottom < vis.top) continue;
            let y = b.top + HeaderTop;
            drawFigures(b, y);
            y += figuresHeight(b);
            for (let i = 0; i < b.d.header.length; i++) {
                const x = Padding + HeaderLeft;
                drawText(b.d.header[i][0], 'header', b.headerColours[i], x, y, HeaderLine);
                y += HeaderLine + 1;
            }
            ox = Padding; oy = b.canvasTop;
            diagram();
            const cv = { left: vis.left - Padding, top: vis.top - b.canvasTop, right: vis.right - Padding, bottom: vis.bottom - b.canvasTop };
            const selected = b.d.index === selStatement ? nodeOf(b, selNode) : null;
            const flashNode = flash && flash.statement === b.d.index ? nodeOf(b, flash.node) : null;
            const flashColour = flashNode ? currentFlash() : null;
            for (const n of b.layout.nodes)
                if (n.boxBottom + NodeOverhang >= cv.top && n.boxTop - NodeOverhang <= cv.bottom && n.left - n.d.wide <= cv.right && n.left + n.d.wide + 120 >= cv.left)
                    drawNode(b, n, m, mode, n === selected, n === flashNode ? flashColour : null);
            const visible = b.layout.arrows.filter(a => {
                const l = a.tipX - 80, r = a.endX, t = Math.min(Math.min(a.tipY, a.endY) - 20, a.rowsLabelBaseline - 16), btm = Math.max(a.tipY, a.endY) + 20;
                return l <= cv.right && r >= cv.left && t <= cv.bottom && btm >= cv.top;
            });
            for (const a of visible) drawArrowBorder(a);
            for (const a of visible) drawArrow(a);
            for (const a of visible) drawArrowLabels(a);
            for (const a of visible) {
                if (a.toggle) drawToggle(a.child, arrowToggleRect(a), a.child.stub);
                if (a.hidden) a.hidden.forEach((n, k) => drawToggle(n, hiddenRect(a, k), true));
            }
            drawSpans();
            ox = oy = 0;
        }
        flushText();
    }

    function drawFigures(b, top) {
        const iconTop = top + (FigureLine - FigureIcon) / 2, places = placesOf(b);
        b.d.figures.forEach((f, i) => {
            const x = places[i][0];
            drawImage(picture(P.figureIcons[f[0]]), x, iconTop, FigureIcon, FigureIcon, false);
            drawText(f[1], 'header', C.header, x + FigureIcon + FigureIconGap, top, FigureLine);
        });
        identity();
    }

    // DiagramView.FiguresOf: [left, width] of each, icon and value
    function placesOf(b) {
        let x = Padding + HeaderLeft;
        return b.d.figures.map(f => {
            const place = [x, FigureIcon + FigureIconGap + W(f[1], 'header')];
            x += place[1] + FigureGap;
            return place;
        });
    }

    function drawNode(b, n, m, mode, selected, flashColour) {
        const d = n.d, notRun = !!d.notRun;
        if (flashColour) fillRounded(flashColour, nodeFrame(n), 6);
        if (selected) strokeRounded(C.frame, 2, iconFrame(n), 4);
        const ix = n.iconLeft, iy = n.iconTop;
        if (d.stub) {
            strokeRounded(fade(C.stub, notRun), 1, [ix + 0.5, iy + 0.5, IconSize - 1, IconSize - 1], 6, true);
            drawCentred('…', 'ellipsis', fade(C.stub, notRun), ix + IconSize / 2, iy + 4, 21);
        }
        else drawImage(picture(P.icons[d.icon]), ix, iy, IconSize, IconSize, notRun);
        if (d.badge != null) drawImage(picture(P.overlays[d.badge]), ix - 5, iy + 17, 18, 18, notRun);
        // DiagramIcons.Overlay: 2 Parallelism, 3 Batch
        if (d.parallel) drawImage(picture(P.overlays[2]), ix + 20, iy + 18, 16, 16, notRun);
        if (d.batch) drawImage(picture(P.overlays[3]), ix + 20, iy - 2, 14, 14, notRun);
        if (d.toggle) drawToggle(n, toggleRect(n), n.stub);

        // Share above an operator, estimated cost above the statement
        if (n.op) {
            const text = (cumulative ? d.total : d.share)[m];
            const w = W(text, 'nodeBold') + 8;
            const x = n.centerX - w / 2, top = labelTop(n) - 1;
            const part = (cumulative ? d.totalShade : d.shade)[m];
            const shade = tint(kindOf(mode), part);
            if (shade) span(fade(shade, notRun), spanBox('nodeBold', x, w, top, LineHeight, LineHeight), 3, part >= FrameFrom);
            drawText(text, 'nodeBold', fade(C.costText, notRun), x + 4, top, LineHeight);
        }
        else drawCentred(b.d.cost, 'nodeBold', C.costText, n.centerX, labelTop(n), LineHeight);

        const ink = fade(C.text, notRun);
        const reads = tint('reads', d.readsShade);
        const beside = d.readsBeside ? d.reads : null;
        if (d.alias != null) drawText(d.alias, 'node', ink, n.iconRight + 7, n.iconCenterY - (beside != null ? 14 : 6.5), 13);
        if (beside != null) drawSpanLine(beside, n.iconRight + 7 + (reads ? 3 : 0), n.iconCenterY - (d.alias != null ? 0 : 7.5), ink, reads, d.readsShade, notRun);

        const nameTop = n.top + NodePad + IconSize + NameGap;
        drawCentred(d.label, 'node', ink, n.centerX, nameTop, LineHeight);
        if (d.label2 != null) drawCentred(d.label2, 'node', ink, n.centerX, nameTop + LineHeight, LineHeight);

        let lineTop = n.top + d.height;
        if (d.duration != null) {
            drawStatLine(d.duration, n.centerX, lineTop, ink, tint('duration', d.durationShade), d.durationShade, notRun);
            lineTop += StatLineHeight;
        }
        if (d.cpu != null) {
            drawStatLine(d.cpu, n.centerX, lineTop, fade(C.cpu, notRun), tint('cpu', d.cpuShade), d.cpuShade, notRun);
            lineTop += StatLineHeight;
        }
        if (d.reads != null && !d.readsBeside) drawStatLine(d.reads, n.centerX, lineTop, ink, reads, d.readsShade, notRun);
    }

    function drawStatLine(text, cx, top, colour, shade, part, notRun) { drawSpanLine(text, cx - W(text, 'small') / 2, top, colour, shade, part, notRun); }

    function drawSpanLine(text, left, top, colour, shade, part, notRun) {
        if (shade) span(fade(shade, notRun), spanBox('small', left - 3, W(text, 'small') + 6, top, StatLineHeight), 3, part >= FrameFrom);
        drawText(text, 'small', colour, left, top, StatLineHeight);
    }

    // DiagramView.DrawToggle
    // The sign is two bars: a font's minus and plus sit below the circle's centre
    function drawToggle(n, r, plus) {
        const hot = n === hotToggle;
        // On a whole device pixel, to keep the sign sharp
        r = [(devX(r[0]) - originX) / S - ox, (devY(r[1]) - originY) / S - oy, r[2], r[3]];
        ctx.beginPath();
        ctx.ellipse(r[0] + 0.5 + (r[2] - 1) / 2, r[1] + 0.5 + (r[3] - 1) / 2, (r[2] - 1) / 2, (r[3] - 1) / 2, 0, 0, 2 * Math.PI);
        ctx.fillStyle = css(hot ? C.toggleHoverBack : C.toggleBack);
        ctx.fill();
        ctx.strokeStyle = css(hot ? C.toggleHoverBorder : C.toggleBorder);
        ctx.lineWidth = 1;
        ctx.stroke();
        const cx = r[0] + r[2] / 2, cy = r[1] + r[3] / 2, sign = 7;
        ctx.fillStyle = css(C.toggleText);
        ctx.fillRect(cx - sign / 2, cy - 0.5, sign, 1);
        if (plus) ctx.fillRect(cx - 0.5, cy - sign / 2, 1, sign);
    }

    // DiagramView.ShapeOf: straight runs moved to whole device pixels
    function shapeOf(a) {
        const s = S, dx = originX + s * ox, dy = originY + s * oy;
        if (a.shapeScale === s && a.shapeX === dx && a.shapeY === dy) return a.shape;
        const half = a.strokeWidth * s / 2;
        const onPixel = (v, d) => (Math.floor(d + s * v + 0.5) - d) / s;
        const centre = (v, d) => (Math.floor(d + s * v - half + 0.5) + half - d) / s;
        a.shape = { points: a.points.map(p => [onPixel(p[0], dx), centre(p[1], dy)]), tipX: onPixel(a.tipX, dx), tipY: centre(a.tipY, dy), baseX: onPixel(a.shaftStart, dx) };
        a.shapeScale = s; a.shapeX = dx; a.shapeY = dy;
        return a.shape;
    }

    function polyline(points, colour, width) {
        ctx.beginPath();
        ctx.moveTo(points[0][0], points[0][1]);
        for (let i = 1; i < points.length; i++) ctx.lineTo(points[i][0], points[i][1]);
        ctx.strokeStyle = css(colour); ctx.lineWidth = width; ctx.lineJoin = 'round'; ctx.lineCap = 'butt';
        ctx.stroke();
    }

    function triangle(colour, baseX, top, bottom, tipX, tipY) {
        ctx.beginPath();
        ctx.moveTo(baseX, top); ctx.lineTo(baseX, bottom); ctx.lineTo(tipX, tipY);
        ctx.closePath();
        ctx.fillStyle = css(colour);
        ctx.fill();
    }

    const divergenceIndex = a => (a.f.divergence | 0) + 3;

    function drawArrowBorder(a) {
        if (!(a.f.divergence | 0)) return;
        const edge = fade(divergenceEdge[divergenceIndex(a)], a.f.notRun);
        const shape = shapeOf(a);
        polyline(shape.points, edge, a.strokeWidth + 2);
        if (a.headCovered) return;
        const rim = headRim(a.strokeWidth, 1), half = headHalf(a.strokeWidth);
        triangle(edge, shape.baseX, shape.tipY - half - rim.corner, shape.tipY + half + rim.corner, shape.tipX - rim.tip, shape.tipY);
    }

    function drawArrow(a) {
        const colour = fade(divergence[divergenceIndex(a)], a.f.notRun);
        const shape = shapeOf(a);
        polyline(shape.points, colour, a.strokeWidth);
        if (a.headCovered) return;
        const half = headHalf(a.strokeWidth);
        triangle(colour, shape.baseX, shape.tipY - half, shape.tipY + half, shape.tipX, shape.tipY);
    }

    function drawArrowLabels(a) {
        const f = a.f;
        label(f.rows, f.skew ? 'smallBold' : 'small', f.skew || f.read != null ? C.skew : C.rowLabel, a.labelRight, a.rowsLabelBaseline, f.notRun);
        if (f.read != null) label(f.read, 'small', C.skew, a.labelRight, a.readLabelBaseline, f.notRun);
        if (f.size != null) label(f.size, 'small', C.rowLabelSub, a.labelRight, a.sizeLabelBaseline, f.notRun);
    }

    // ------------------------------------------------------------------ Selection, folds, flash (DiagramView)

    function highlight(statementIndex, nodeId, scroll, flashKind) {
        selStatement = statementIndex;
        selNode = nodeId;
        const b = blockByIndex.get(statementIndex);
        const op = b ? b.opById.get(nodeId) : null;
        if (op) {
            let changed = false;
            for (let a = op; a && b.folded.size > 0; a = a.parent >= 0 ? b.d.ops[a.parent] : null) changed = b.folded.delete(a.id) || changed;
            changed = b.hidden.delete(op.id) || changed;
            if (changed) refold([b]);
        }
        invalidate();
        if (!scroll || !b) return;
        hideTip();
        quietAt = lastMouse;
        const n = nodeOf(b, nodeId);
        if (!n) return;
        const r = nodeFrame(n);
        ensureVisible(Padding + r[0], b.canvasTop + r[1], r[2], r[3]);
        startFlash(statementIndex, nodeId, flashKind || 'cost');
    }

    function ensureVisible(x, y, w, h) {
        const left = view.scrollLeft, top = view.scrollTop;
        if (x >= left && y >= top && x + w <= left + viewW && y + h <= top + viewH) return;
        view.scrollTo(x + w / 2 - viewW / 2, y + h / 2 - viewH / 2);
    }

    function startFlash(statementIndex, nodeId, kind) {
        const bar = T.bars[kind];
        if (!bar) return;
        flash = { statement: statementIndex, node: nodeId, colour: bar, start: performance.now() };
        (function tick() {
            if (!flash) return;
            invalidate();
            if (performance.now() - flash.start >= FlashMs) { flash = null; invalidate(); return; }
            requestAnimationFrame(tick);
        })();
    }

    function currentFlash() {
        if (!flash) return null;
        const left = 1 - (performance.now() - flash.start) / FlashMs;
        return left <= 0 ? null : [flash.colour[0], flash.colour[1], flash.colour[2], roundEven(255 * left)];
    }

    function toggle(b, n) {
        if (!n.op || !n.d.toggle) return;
        if (n.stub) b.folded.delete(n.op.id); else b.folded.add(n.op.id);
        refold([b]);
    }

    // DiagramView.ShowHidden
    function showHidden(b, n) {
        b.hidden.delete(n.op.id);
        refold([b]);
    }

    function refold(changed) {
        hideTip();
        for (const b of changed) relayout(b);
        restack();
        invalidate();
    }

    const sameIds = (x, y) => x.size === y.size && [...x].every(id => y.has(id));

    // DiagramView.FoldAll
    function foldAll(skeleton, hidden) {
        const changed = [];
        for (const b of blocks) {
            const folds = new Set(skeleton(b)), hide = hidden ? new Set(hidden(b)) : b.hidden;
            if (sameIds(folds, b.folded) && sameIds(hide, b.hidden)) continue;
            b.folded = folds;
            b.hidden = hide;
            changed.push(b);
        }
        refold(changed);
    }

    function expandAll() {
        const changed = blocks.filter(b => b.folded.size > 0 || b.hidden.size > 0);
        for (const b of changed) { b.folded.clear(); b.hidden.clear(); }
        refold(changed);
    }

    function setArrowMode(mode) {
        if (mode === arrowMode) return;
        arrowMode = mode;
        refold(blocks);
    }

    // ---- "Heaviest by ..." (HeaviestSteps.Next, but stops at the last)
    let heavyKind = null, heavyAt = -1, heavyOp = null;
    const heavyPosition = kind => heavyKind === kind ? heavyAt : -1;
    function goToHeaviest(kind) {
        const list = P.heaviest[kind] || [], step = heavyPosition(kind) + 1;
        if (step < 0 || step >= list.length) return;
        heavyKind = kind; heavyAt = step; heavyOp = list[step];
        highlight(heavyOp[0], heavyOp[1], true, kind);
    }

    // ------------------------------------------------------------------ Mouse (DiagramView)

    function toLogical(e) { const r = view.getBoundingClientRect(); return { x: e.clientX - r.left + view.scrollLeft, y: e.clientY - r.top + view.scrollTop }; }

    const inRect = (r, x, y) => x >= r[0] && x < r[0] + r[2] && y >= r[1] && y < r[1] + r[3];

    function distance(x, y, a, b) {
        const dx = b[0] - a[0], dy = b[1] - a[1], len = dx * dx + dy * dy;
        const t = len === 0 ? 0 : Math.max(0, Math.min(1, ((x - a[0]) * dx + (y - a[1]) * dy) / len));
        const px = a[0] + t * dx - x, py = a[1] + t * dy - y;
        return Math.sqrt(px * px + py * py);
    }

    // DiagramView.HitTest: an arrow counts as its child
    function hitTest(p) {
        for (const b of blocks) {
            if (p.y < b.canvasTop - 30 || p.y > b.bottom) continue;
            const x = p.x - Padding, y = p.y - b.canvasTop, l = b.layout;
            for (const n of l.nodes) if (n.d.toggle && inRect(toggleRect(n), x, y)) return { block: b, node: n, toggle: true };
            for (const a of l.arrows) {
                if (a.toggle && inRect(arrowToggleRect(a), x, y)) return { block: b, node: a.child, toggle: true };
                if (a.hidden) for (let k = 0; k < a.hidden.length; k++)
                    if (inRect(hiddenRect(a, k), x, y)) return { block: b, node: a.hidden[k], toggle: true, hidden: true };
            }
            for (const n of l.nodes)
                if (x >= n.left && x <= n.left + n.d.width && y >= n.top - (n.isStatement ? 0 : CostLabelHeight) && y <= n.top + n.d.height)
                    return { block: b, node: n, toggle: false };
            for (let i = l.arrows.length - 1; i >= 0; i--) {
                const a = l.arrows[i], reach = Math.max(4, a.strokeWidth / 2 + 2), pts = a.points;
                for (let s = 0; s < pts.length; s++)
                    if (distance(x, y, pts[s], s + 1 < pts.length ? pts[s + 1] : [a.tipX, a.tipY]) <= reach) return { block: b, node: a.child, toggle: false };
            }
        }
        return null;
    }

    // DiagramView.FigureAt: { node, keep } of the figure of a statement's header with a tooltip
    function figureAt(p) {
        for (const b of blocks) {
            const top = b.top + HeaderTop;
            if (p.y < top || p.y >= top + FigureLine) continue;
            const places = placesOf(b), i = places.findIndex(f => p.x >= f[0] && p.x < f[0] + f[1]);
            if (i >= 0 && b.figureTips[i]) return { node: b.figureTips[i], keep: () => onScreen(places[i][0], top, places[i][1], FigureLine) };
        }
        return null;
    }

    // From the content to the window's pixels
    function onScreen(x, y, w, h) {
        const at = view.getBoundingClientRect(), left = at.left + x - view.scrollLeft, top = at.top + y - view.scrollTop;
        return { left: left, top: top, right: left + w, bottom: top + h };
    }

    // The node's place, a hidden operator's "+"
    function placeOf(b, n) {
        const r = hiddenRectOf(b, n) || nodeFrame(n);
        return onScreen(Padding + r[0], b.canvasTop + r[1], r[2], r[3]);
    }

    let pan = null, lastMouse = null, quietAt = null;

    canvas.addEventListener('mousedown', e => {
        closeMenu();
        if (e.button !== 0) return;
        hideTip();
        const hit = hitTest(toLogical(e));
        if (hit && hit.hidden) { showHidden(hit.block, hit.node); e.preventDefault(); return; }
        if (hit && hit.toggle) { toggle(hit.block, hit.node); e.preventDefault(); return; }
        if (hit && e.detail === 2 && hit.node.d.toggle) { toggle(hit.block, hit.node); e.preventDefault(); return; }
        if (hit && !hit.node.stub) {
            const nodeId = hit.node.isStatement ? StatementNode : hit.node.op.id;
            // Another operator is selected: "Heaviest by ..." starts over
            if (heavyOp && !(heavyOp[0] === hit.block.d.index && heavyOp[1] === nodeId)) { heavyKind = null; heavyAt = -1; heavyOp = null; }
            highlight(hit.block.d.index, nodeId, false);
            e.preventDefault();
            return;
        }
        if (hit) return;
        view.focus({ preventScroll: true });
        pan = { x: e.clientX, y: e.clientY, sx: view.scrollLeft, sy: view.scrollTop };
        canvas.style.cursor = 'move';
        e.preventDefault();
    });

    window.addEventListener('mousemove', e => {
        lastMouse = e.screenX + ',' + e.screenY;
        if (pan) { view.scrollTo(pan.sx - (e.clientX - pan.x), pan.sy - (e.clientY - pan.y)); return; }
        if (e.target !== canvas) return;
        const p = toLogical(e), hit = hitTest(p);
        canvas.style.cursor = hit && (hit.toggle || !hit.node.isStatement) ? 'pointer' : 'default';
        const hot = hit && hit.toggle ? hit.node : null;
        if (hot !== hotToggle) { hotToggle = hot; invalidate(); }
        // No tooltip after a jump until the mouse moves
        if (quietAt === lastMouse) return;
        quietAt = null;
        const at = hit ? { node: hit.node, keep: () => placeOf(hit.block, hit.node) } : figureAt(p);
        if (!at) {
            clearTimeout(showTimer); pendingTip = null;
            if (tipFor) scheduleHide();
            return;
        }
        clearTimeout(hideTimer);
        if (at.node === tipFor) return;
        if (at.node !== pendingTip) tipSoon(at.node, at.keep, e, 400);
    });

    // Shows a tooltip after a while, unless another is wanted by then
    function tipSoon(n, keep, e, wait) {
        pendingTip = n;
        clearTimeout(showTimer);
        showTimer = setTimeout(() => { if (pendingTip === n) unpackTips().then(() => { if (pendingTip === n) showTip(n, keep(), e.clientX, e.clientY); }); }, wait);
    }

    window.addEventListener('mouseup', () => { if (pan) { pan = null; canvas.style.cursor = 'default'; } });
    canvas.addEventListener('mouseleave', () => {
        clearTimeout(showTimer); pendingTip = null;
        if (hotToggle) { hotToggle = null; invalidate(); }
        if (tipFor) scheduleHide();
    });
    canvas.addEventListener('contextmenu', e => { e.preventDefault(); hideTip(); showMenu(e.clientX, e.clientY); });
    // Several scroll events in a frame paint once
    view.addEventListener('scroll', () => { hideTip(); closeMenu(); invalidate(); followScroll(); }, { passive: true });
    // The window or the grid above resizes the view
    new ResizeObserver(() => {
        if (view.clientWidth === viewW && view.clientHeight === viewH && (window.devicePixelRatio || 1) === S) return;
        hideTip(); closeMenu(); resize();
    }).observe(view);
    window.addEventListener('keydown', e => {
        if (e.key === 'Escape') { closeMenu(); hideTip(); return; }
        // Alt+1 .. Alt+4: Heaviest by Duration, CPU, I/O, Estimated Cost
        if (e.altKey && !e.ctrlKey && !e.shiftKey && e.key >= '1' && e.key <= '4') {
            const kind = ['duration', 'cpu', 'reads', 'cost'][e.key - 1];
            if (P.actual || kind === 'cost') goToHeaviest(kind);
            e.preventDefault();
        }
    });

    // ------------------------------------------------------------------ Tooltip (DiagramTooltipWindow)

    let tip = null, tipFor = null, pendingTip = null, showTimer = 0, hideTimer = 0;
    const measure = document.createElement('canvas').getContext('2d');
    const tipFont = key => fontCss(key, T.fonts[key].px);
    const natural = (text, key) => { if (!text) return 0; measure.font = tipFont(key); return Math.ceil(measure.measureText(text).width); };
    // DiagramTooltipWindow.BulletIndent
    const TipBulletIndent = 12;
    // Cuts each line to w pixels with an ellipsis and keeps the colours: { text, runs }
    function cutCode(text, list, w) {
        const lines = codeLines(text);
        let out = '';
        const kept = [];
        lines.forEach((c, i) => {
            const keep = fitCode(c.text, w);
            const at = out.length;
            out += c.text.slice(0, keep);
            for (const r of list) {
                const start = Math.max(r[0], c.start), end = Math.min(r[0] + r[1], c.start + keep);
                if (end > start) kept.push([at + start - c.start, end - start, r[2]]);
            }
            if (keep < c.text.length) out += '…';
            if (i < lines.length - 1) out += '\n';
        });
        return { text: out, runs: kept };
    }

    // How many characters fit w pixels, with room for the ellipsis
    function fitCode(text, w) {
        if (natural(text, 'tipCode') <= w) return text.length;
        let lo = 0, hi = text.length;
        while (lo < hi) {
            const mid = (lo + hi + 1) >> 1;
            if (natural(text.slice(0, mid) + '…', 'tipCode') <= w) lo = mid; else hi = mid - 1;
        }
        while (lo > 0 && /\s/.test(text[lo - 1])) lo--;
        return lo;
    }

    // Lines with their start positions
    function codeLines(text) {
        const lines = [];
        for (let start = 0; ;) {
            const nl = text.indexOf('\n', start);
            const end = nl < 0 ? text.length : nl;
            lines.push({ text: text.slice(start, end > start && text[end - 1] === '\r' ? end - 1 : end), start: start });
            if (nl < 0) return lines;
            start = nl + 1;
        }
    }
    // As CSS line-height: normal
    const lineH = key => { const m = T.fonts[key]; return roundEven(m.ascent * m.px) + roundEven(m.descent * m.px) + roundEven(m.lineGap * m.px); };

    function scheduleHide() {
        clearTimeout(hideTimer);
        hideTimer = setTimeout(() => { if (tip && tip.matches(':hover')) return; hideTip(); }, 150);
    }

    function hideTip() {
        clearTimeout(showTimer); clearTimeout(hideTimer);
        pendingTip = null; tipFor = null;
        if (tip) { tip.remove(); tip = null; }
    }

    function el(tag, cls, style, text) {
        const e = document.createElement(tag);
        if (cls) e.className = cls;
        if (style) Object.assign(e.style, style);
        if (text != null) e.textContent = text;
        return e;
    }

    // list: [start, length, colour] each
    function runs(parent, text, list) {
        let at = 0;
        for (const r of list) {
            if (r[0] > at) parent.appendChild(document.createTextNode(text.slice(at, r[0])));
            parent.appendChild(el('span', null, { color: r[2] }, text.substr(r[0], r[1])));
            at = r[0] + r[1];
        }
        if (at < text.length) parent.appendChild(document.createTextNode(text.slice(at)));
    }

    // sql is [text, start, length, kind, ...] (WebDiagram.WriteColoured)
    function sqlRuns(sql) {
        const list = [];
        for (let i = 1; i + 2 < sql.length; i += 3) list.push([sql[i], sql[i + 1], T.sql[sql[i + 2]]]);
        return list;
    }

    // Tooltips (WebDiagram.TipList) are unpacked in idle time, or when first asked for
    const documentRead = new Promise(done => document.readyState === 'loading' ? document.addEventListener('DOMContentLoaded', done) : done()); // #tips comes after this script
    let tipTexts = null, tipsUnpacked = null;
    function unpackTips() {
        return tipsUnpacked || (tipsUnpacked = documentRead.then(() => {
            const block = document.getElementById('tips'), text = block.textContent;
            block.remove();
            return unpack(text);
        }).then(text => { tipTexts = text.split('\n'); }));
    }

    // Parsed when first shown, then kept
    // A stub's lines are written here (DiagramLayout.StubTooltipOf)
    function tipOf(d, ops) {
        if (typeof d.tip !== 'number') return d.tip;
        const t = JSON.parse(tipTexts[d.tip]);
        // Labels to texts; a repeated warning gets its count: "… ×3"
        if (typeof t.description === 'number') t.description = P.labels[t.description];
        if (t.warnings) for (const w of t.warnings) w.splice(0, 2, P.labels[w[0]] + (w[1] > 1 ? ' ×' + w[1] : ''));
        for (const s of t.sections) if (s.lines) s.lines = s.lines.map(l => P.labels[l]);
        else if (s.fold) {
            s.lines = s.fold.map(i => { const o = ops[i], n = o.node; return o.id + '  ' + n.label + (n.label2 ? ' ' + n.label2 : '') + '  ' + n.share[0]; });
            if (s.more > 0) s.lines.push('… and ' + s.more + ' more');
        }
        return d.tip = t;
    }

    // DiagramTooltipWindow.LayOut
    function buildTip(n, maxWidth, allowNarrow) {
        const d = n.d, t = tipOf(d, n.block.d.ops);
        const labelText = t.header != null ? t.header : d.label;
        const iconUri = d.stub ? null : P.icons[d.icon];
        const textH = lineH('tip');
        const tables = [t.props].concat(t.sections.filter(s => s.pairs).map(s => s.pairs));
        const keyOf = r => P.labels[r[0]];
        const valueText = v => typeof v === 'boolean' ? (v ? 'True' : 'False') : v;

        // Name and tables set the width; expressions and columns widen it up to T.tipTextWidth, then wrap. The description
        // and the warnings wrap within it
        const headIndent = IconSize + 8;
        const header = iconUri != null || !!labelText || !!t.description;
        let nat = header ? headIndent + natural(labelText, 'tipHeader') : 0;
        let running = 0;
        const warnings = t.warnings || [];
        const compact = !header; // Without a header: narrow, figures right aligned
        let keyColumn = compact ? 0 : 190, shareValue = 0, sharePercent = 0, valueWidth = 0, pairs = 0;
        for (const tb of tables) for (const r of tb.rows) {
            pairs++;
            keyColumn = Math.max(keyColumn, natural(keyOf(r) + ':', 'tip'));
            if (r.length > 3) { shareValue = Math.max(shareValue, natural(valueText(r[1]), 'tip')); sharePercent = Math.max(sharePercent, natural(r[5], 'tip')); }
            else valueWidth = Math.max(valueWidth, typeof r[1] === 'boolean' ? 13 : natural(r[1], 'tip'));
        }
        keyColumn += 14;
        const shared = tables.some(tb => tb.rows.some(r => r.length > 3));
        if (shared) valueWidth = Math.max(valueWidth, shareValue + 16 + sharePercent + 16 + 90);
        if (pairs > 0) nat = Math.max(nat, keyColumn + valueWidth);
        for (const s of t.sections) if (!s.pairs) for (const l of s.lines) {
            const text = Array.isArray(l) ? l[0] : l;
            if (s.code && text.indexOf('\n') >= 0) for (const c of codeLines(text)) running = Math.max(running, natural(c.text, 'tipCode'));
            else running = Math.max(running, natural(text, s.code ? 'tipCode' : 'tip'));
        }
        nat = Math.max(nat, Math.min(running, T.tipTextWidth));
        const width = Math.min(maxWidth, Math.max(allowNarrow ? 0 : 240, nat + 2 * 6 + (compact ? 0 : 12) + 2));
        const cw = width - 2 * 6 - 2;

        const root = el('div', 'tip', { width: width + 'px', background: T.tipBack, borderColor: T.tipBorder, color: T.text, font: tipFont('tip'), lineHeight: textH + 'px' });
        let focus = null;
        const align = compact ? 'right' : '';
        const rule = (above, below) => root.appendChild(el('div', 'rule', { background: T.tipRule, marginTop: above + 'px', marginBottom: (below - 1) + 'px' }));
        let pieces = 0;
        function table(tb, gapAbove) {
            if (!tb || tb.rows.length === 0) return;
            const kc = Math.min(keyColumn, Math.max(Math.floor(cw * 0.6), cw - valueWidth));
            const breaks = new Set(tb.breaks || []);
            const box = el('div', null, { paddingTop: (2 + (gapAbove || 0)) + 'px', paddingBottom: '2px' });
            root.appendChild(box);
            tb.rows.forEach((r, i) => {
                if (breaks.has(i)) box.appendChild(el('div', 'rule', { background: T.tipRule, marginTop: '2px', marginBottom: '2px' }));
                const marked = r[2] === 1;
                const row = el('div', 'row');
                row.appendChild(el('div', 'key', { width: (kc - 14) + 'px', marginRight: '14px', color: marked ? T.tipMark : T.tipKey }, keyOf(r) + ':'));
                const ink = marked ? T.tipMark : T.text;
                if (r.length > 3) {
                    row.appendChild(el('div', 'value', { flex: 'none', width: shareValue + 'px', textAlign: align, color: ink }, valueText(r[1])));
                    row.appendChild(el('div', 'pct', { width: sharePercent + 'px', marginLeft: '16px', textAlign: align, color: ink }, r[5]));
                    const bar = T.bars[r[4]];
                    if (bar) {
                        const rgb = 'rgb(' + bar.join(',') + ')', edge = 'rgb(' + outline(bar.concat(255)).slice(0, 3).join(',') + ')';
                        const b = el('div', 'bar', { width: '90px', height: Math.max(3, textH - 6) + 'px', marginLeft: '16px', borderColor: T.tipRule });
                        const share = Math.max(0, Math.min(100, r[3]));
                        if (share > 0) b.appendChild(el('div', null, { width: 'calc(' + share + '% + 1px)', background: rgb, borderColor: edge }));
                        row.appendChild(b);
                    }
                }
                else if (typeof r[1] === 'boolean') { const v = el('div', 'value'); v.appendChild(el('span', 'check' + (r[1] ? ' on' : ''))); row.appendChild(v); }
                else row.appendChild(el('div', 'value', { color: ink }, r[1]));
                box.appendChild(row);
                if (tb.focusFrom != null && i >= tb.focusFrom && i < tb.focusTo) (focus = focus || []).push(row);
                pieces++;
            });
        }
        function sectionTitle(title, warn) {
            if (pieces > 0) rule(3, 0);
            root.appendChild(el('div', 'title', { font: tipFont('tipBold'), color: warn ? T.tipWarn : T.text }, title + ':'));
            pieces++;
        }
        function section(s) {
            sectionTitle(s.title);
            if (s.pairs) { table(s.pairs); return; }
            for (const l of s.lines) {
                const line = el('div', 'line', s.code ? { font: tipFont('tipCode'), lineHeight: lineH('tipCode') + 'px' } : null);
                const text = Array.isArray(l) ? l[0] : l;
                const list = Array.isArray(l) ? sqlRuns(l) : [];
                if (s.code && text.indexOf('\n') >= 0) { codeBlock(line, text, list); pieces++; continue; }
                if (list.length > 0) runs(line, text, list);
                else line.textContent = text; // Wraps: a predicate, a column list
                root.appendChild(line);
                pieces++;
            }
        }
        // DiagramTooltipWindow.CodeBlock
        function codeBlock(line, text, list) {
            const cut = cutCode(text, list, cw - 1);
            line.style.whiteSpace = 'pre';
            line.style.overflowWrap = 'normal';
            runs(line, cut.text, cut.runs);
            root.appendChild(line);
        }

        if (header) {
            const head = el('div', 'head');
            if (iconUri) { const img = el('img'); img.src = iconUri; head.appendChild(img); }
            const words = el('div', null, { minWidth: 0, flex: '1 1 auto' });
            if (labelText) words.appendChild(el('div', 'label', { font: tipFont('tipHeader'), lineHeight: lineH('tipHeader') + 'px', overflowWrap: 'anywhere' }, labelText));
            if (t.description) words.appendChild(el('div', null, { color: T.tipDesc, paddingBottom: '2px', overflowWrap: 'anywhere' }, t.description));
            head.appendChild(words);
            root.appendChild(head);
            rule(2, 3);
            pieces++;
        }
        else root.appendChild(el('div', null, { height: '3px' }));
        table(t.props);
        const before = Math.min(t.warningsAt | 0, t.sections.length);
        for (let i = 0; i < before; i++) section(t.sections[i]);
        if (warnings.length > 0) {
            sectionTitle('Warnings', true);
            for (const w of warnings) {
                const item = el('div', 'line warn');
                item.appendChild(el('span', 'bullet', { width: TipBulletIndent + 'px', color: T.tipBullet }, '•'));
                const line = el('span');
                const list = [];
                for (let i = 1; i + 1 < w.length; i += 2) list.push([w[i], w[i + 1], T.tipMark]);
                runs(line, w[0], list);
                item.appendChild(line);
                root.appendChild(item);
            }
        }
        for (let i = before; i < t.sections.length; i++) section(t.sections[i]);
        return { root: root, width: width, focus: focus };
    }

    // DiagramTooltipWindow.ShowNear: right, left, below or above keep (left, top, right, bottom), never over it
    // Narrowed when no side has room, scrolled when taller than the window
    function showTip(n, keep, mouseX, mouseY) {
        hideTip();
        const margin = 6, gap = 14, bar = T.tipBarWidth;
        const screen = { left: 0, top: 0, right: document.documentElement.clientWidth, bottom: document.documentElement.clientHeight };
        const maxH = screen.bottom - screen.top - 2 * margin;
        let built, w, h;
        function lay(maxWidth, narrow) {
            if (tip) tip.remove();
            built = buildTip(n, maxWidth, narrow);
            tip = built.root;
            tip.style.left = '-10000px'; tip.style.top = '0px';
            document.body.appendChild(tip);
            h = Math.min(tip.offsetHeight, maxH);
            w = built.width;
            if (tip.offsetHeight > maxH) { w += bar; tip.style.width = w + 'px'; tip.style.height = h + 'px'; }
        }
        lay(900, false);
        const roomRight = screen.right - margin - (keep.right + gap), roomLeft = keep.left - gap - margin - screen.left;
        let left, top = null;
        if (w <= roomRight) left = keep.right + gap;
        else if (w <= roomLeft) left = keep.left - gap - w;
        else {
            const roomBelow = screen.bottom - margin - (keep.bottom + gap), roomAbove = keep.top - gap - margin - screen.top;
            if (h <= roomBelow || h <= roomAbove) {
                left = Math.max(screen.left + margin, Math.min(mouseX - w / 2, screen.right - w - margin));
                top = h <= roomBelow ? keep.bottom + gap : keep.top - gap - h;
            }
            else {
                const narrow = Math.max(200, Math.max(roomRight, roomLeft));
                lay(narrow - bar, true);
                left = roomRight >= roomLeft ? keep.right + gap : Math.max(screen.left + margin, keep.left - gap - w);
            }
        }
        if (top === null) {
            if (built.focus) {
                const first = built.focus[0], last = built.focus[built.focus.length - 1];
                const middle = (first.offsetTop + last.offsetTop + last.offsetHeight) / 2;
                top = (keep.top + keep.bottom) / 2 - middle;
            }
            else {
                top = mouseY + gap;
                if (top + h > screen.bottom - margin) top = mouseY - h - gap;
            }
            top = Math.max(screen.top + margin, Math.min(top, screen.bottom - h - margin));
        }
        tip.style.left = Math.round(left) + 'px';
        tip.style.top = Math.round(top) + 'px';
        tip.addEventListener('mousedown', e => { if (e.offsetX <= tip.clientWidth) hideTip(); }); // Not on the scroll bar
        tip.addEventListener('mouseleave', () => scheduleHide());
        tipFor = n;
    }

    // ------------------------------------------------------------------ The right-click menu (the application's diagram menu without the zoom and All statements)

    let menu = null;
    function closeMenu() { if (menu) { menu.remove(); menu = null; } }

    // MainForm.OnDiagramMenuBeforePopup
    function itemState(command) {
        const [what, arg] = command.split(':');
        switch (what) {
            case 'percent': return { visible: true, enabled: arg === 'cost' || P.actual, checked: costMode === arg, run: () => { costMode = arg; invalidate(); } };
            case 'arrows': return { visible: P.actual, enabled: P.actual, checked: arrowMode === arg, run: () => setArrowMode(arg) };
            case 'cumulativeCosts': return { visible: true, enabled: true, checked: cumulative, run: () => { cumulative = !cumulative; invalidate(); } };
            case 'heaviest': return { visible: P.actual || arg === 'cost', enabled: heavyPosition(arg) + 1 < (P.heaviest[arg] || []).length, run: () => goToHeaviest(arg) };
            case 'compactPlan': return { visible: true, enabled: true, run: () => foldAll(b => b.d.criticalSkeleton, b => b.d.compact) };
            case 'collapseJoins': return { visible: true, enabled: true, run: () => foldAll(b => b.d.joinSkeleton) };
            case 'expandAll': return { visible: true, enabled: true, run: expandAll };
            default: return { visible: false };
        }
    }

    function showMenu(x, y) {
        closeMenu();
        menu = el('div', 'menu');
        let shown = false, groupStarts = false;
        for (const item of P.menu) {
            if (item.group) groupStarts = true;
            const state = itemState(item.command);
            if (!state.visible) continue;
            // The line goes above the group's first visible item
            if (groupStarts && shown) menu.appendChild(el('div', 'sep'));
            groupStarts = false;
            shown = true;
            const row = el('div', 'item' + (state.enabled ? '' : ' off') + (state.checked ? ' checked' : ''));
            const icon = el('span', 'icon');
            if (item.icon) { const img = el('img'); img.src = item.icon; icon.appendChild(img); }
            row.appendChild(icon);
            row.appendChild(el('span', 'caption', null, item.caption.replace(/&(.)/g, '$1')));
            if (item.shortcut) row.appendChild(el('span', 'shortcut', null, item.shortcut));
            if (state.enabled) {
                row.addEventListener('mouseenter', () => row.classList.add('hot'));
                row.addEventListener('mouseleave', () => row.classList.remove('hot'));
                row.addEventListener('mouseup', e => { if (e.button === 0) { closeMenu(); state.run(); } });
            }
            menu.appendChild(row);
        }
        if (!shown) { menu = null; return; }
        menu.addEventListener('mousedown', e => e.stopPropagation());
        menu.addEventListener('contextmenu', e => e.preventDefault());
        menu.style.left = '-10000px';
        document.body.appendChild(menu);
        const w = menu.offsetWidth, h = menu.offsetHeight;
        menu.style.left = Math.max(0, x + w > document.documentElement.clientWidth ? x - w : x) + 'px';
        menu.style.top = Math.max(0, y + h > document.documentElement.clientHeight ? y - h : y) + 'px';
    }
    window.addEventListener('mousedown', () => closeMenu());
    window.addEventListener('blur', () => { closeMenu(); hideTip(); });

    // ------------------------------------------------------------------ Statements grid (the application's Statements grid)

    // A click scrolls the diagram to the statement, the current row follows the scroll
    // With more than GridRows rows the grid scrolls itself
    const GridRows = 15;
    const gridBox = document.getElementById('grid');
    let gridRows = [], gridCurrent = -1;

    function buildGrid() {
        const g = P.grid;
        if (!g || !g.columns.length) { gridBox.remove(); return; }
        gridBox.style.font = T.uiPx + 'px "' + T.uiFont + '", sans-serif';
        gridBox.style.setProperty('--selection', T.gridSelection);
        const table = el('table'), cols = el('colgroup'), head = el('tr'), body = el('tbody');
        let width = 0;
        for (const c of g.columns) {
            const col = el('col'); col.style.width = c.width + 'px'; cols.appendChild(col); width += c.width;
            // Headers are left aligned, as in the application
            const th = el('th', null, null, c.caption);
            th.title = c.caption;
            head.appendChild(th);
        }
        table.style.width = width + 'px';
        const thead = el('thead');
        thead.appendChild(head);
        table.appendChild(cols); table.appendChild(thead); table.appendChild(body);
        g.rows.forEach((r, i) => {
            const tr = el('tr');
            g.columns.forEach((c, k) => {
                const td = el('td', c.right ? 'right' : c.centre ? 'centre' : null);
                if (c.bar && r.bars[k] > 0) {
                    const bar = el('div', 'bar');
                    bar.style.width = 'calc((100% - 3px) * ' + r.bars[k] / 100 + ')';
                    bar.style.background = c.bar; bar.style.borderColor = c.barEdge;
                    td.appendChild(bar);
                }
                td.appendChild(el('span', null, null, r.cells[k]));
                const parts = figureNode(r.tips[k]);
                if (parts) partsTip(td, parts);
                else if (c.statement && r.sql) sqlTip(td, r.sql);
                else if (r.cells[k].length > 12) td.title = r.cells[k];
                tr.appendChild(td);
            });
            tr.addEventListener('mousedown', e => { if (e.button === 0) goToStatement(i); });
            body.appendChild(tr);
            gridRows.push(tr);
        });
        gridBox.appendChild(table);
        // The header, GridRows rows and the horizontal scroll bar
        if (gridRows.length > GridRows) {
            const rows = thead.offsetHeight + GridRows * gridRows[0].offsetHeight;
            gridBox.style.maxHeight = rows + 'px';
            gridBox.style.maxHeight = rows + (gridBox.offsetHeight - gridBox.clientHeight - 1) + 'px';
        }
        setGridCurrent(0);
    }

    // What a figure is made of, beside its cell; stays while the pointer is over either
    function partsTip(td, n) {
        td.addEventListener('mouseenter', e => { clearTimeout(hideTimer); if (tipFor !== n) tipSoon(n, () => td.getBoundingClientRect(), e, 0); });
        td.addEventListener('mouseleave', () => { clearTimeout(showTimer); pendingTip = null; if (tipFor) scheduleHide(); });
    }
    gridBox.addEventListener('scroll', hideTip, { passive: true });

    // Coloured statement text over its cell, always inside the window
    let sqlBox = null, sqlTimer = 0;
    function sqlTip(td, sql) {
        const wait = e => {
            clearTimeout(sqlTimer);
            sqlTimer = setTimeout(() => showSql(sql, e.clientX, e.clientY), 400);
        };
        td.addEventListener('mouseenter', wait);
        td.addEventListener('mousemove', e => { if (!sqlBox) wait(e); });
        td.addEventListener('mouseleave', hideSql);
        td.addEventListener('mousedown', hideSql);
    }

    function showSql(sql, x, y) {
        hideSql();
        sqlBox = el('div', 'sqltip', { font: tipFont('tipCode'), lineHeight: lineH('tipCode') + 'px', background: T.tipBack, borderColor: T.tipBorder, color: T.sql[0] });
        // Cut to the tooltip width, as in the application
        const cut = cutCode(sql[0], sqlRuns(sql), T.tipTextWidth);
        runs(sqlBox, cut.text, cut.runs);
        sqlBox.style.left = '-10000px'; sqlBox.style.top = '0px';
        document.body.appendChild(sqlBox);
        const W = document.documentElement.clientWidth, H = document.documentElement.clientHeight, gap = 14, margin = 6;
        const w = sqlBox.offsetWidth, h = Math.min(sqlBox.offsetHeight, H - 2 * margin);
        sqlBox.style.maxHeight = (H - 2 * margin) + 'px';
        let left = Math.min(x + gap, W - w - margin), top = y + gap;
        if (top + h > H - margin) top = Math.max(margin, y - gap - h);
        sqlBox.style.left = Math.max(margin, left) + 'px';
        sqlBox.style.top = top + 'px';
    }

    function hideSql() {
        clearTimeout(sqlTimer);
        if (sqlBox) { sqlBox.remove(); sqlBox = null; }
    }

    function setGridCurrent(i) {
        if (i === gridCurrent || !gridRows.length) return;
        if (gridCurrent >= 0) gridRows[gridCurrent].classList.remove('current');
        gridCurrent = i;
        gridRows[i].classList.add('current');
        // Scrolls only the grid, not the page
        const row = gridRows[i], top = row.offsetTop - gridBox.querySelector('thead').offsetHeight;
        if (top < gridBox.scrollTop) gridBox.scrollTop = top;
        else if (row.offsetTop + row.offsetHeight > gridBox.scrollTop + gridBox.clientHeight) gridBox.scrollTop = row.offsetTop + row.offsetHeight - gridBox.clientHeight;
    }

    // Keeps the clicked row current: the last statements cannot reach the top
    let clickedTop = null;
    function goToStatement(i) {
        const b = blocks[i];
        if (!b) return;
        hideTip(); closeMenu();
        setGridCurrent(i);
        clickedTop = Math.max(0, Math.min(b.top - Padding, view.scrollHeight - view.clientHeight));
        view.scrollTo(0, b.top - Padding);
        view.focus({ preventScroll: true });
    }

    // Makes current the statement at the top of the view
    function followScroll() {
        if (!gridRows.length) return;
        if (clickedTop !== null) { if (Math.abs(view.scrollTop - clickedTop) < 1) return; clickedTop = null; }
        const top = view.scrollTop + Padding;
        let i = 0;
        while (i + 1 < blocks.length && blocks[i].bottom + BlockGap <= top) i++;
        setGridCurrent(i);
    }

    // ------------------------------------------------------------------ Start

    document.documentElement.style.setProperty('--bar-width', T.tipBarWidth + 'px');
    document.documentElement.style.setProperty('--bar-track', T.barTrack);
    document.documentElement.style.setProperty('--bar-thumb', T.barThumb);
    document.documentElement.style.setProperty('--bar-thumb-hot', T.barThumbHot);
    document.documentElement.style.setProperty('--bar-thumb-drag', T.barThumbDrag);
    document.body.style.background = T.back;
    // Loaded early, to be ready for the first paint
    for (const k in P.figureIcons) picture(P.figureIcons[k]);
    restack();
    buildGrid();
    resize();
    view.focus({ preventScroll: true });

    // Idle time: the remaining layouts one by one, then the tooltips
    const idle = window.requestIdleCallback || (work => setTimeout(() => work({ timeRemaining: () => 10 }), 1));
    let unlaid = 0;
    idle(function layOut(deadline) {
        while (unlaid < blocks.length && deadline.timeRemaining() > 0) void blocks[unlaid++].layout;
        if (unlaid < blocks.length) idle(layOut); else unpackTips();
    });

    // For WebDiagramTests (#dump): every layout, compared with the application's
    if (location.hash === '#dump') unpackTips().then(() => {
        const out = [];
        const r2 = v => Math.round(v * 1e6) / 1e6;
        // Statements whose first layout differs from the size in PLAN
        const sized = blocks.filter(b => { const l = layout(b, estimatedArrows()); return l.width !== b.d.size[0] || l.height !== b.d.size[1]; }).length;
        const folds = { start: b => b.d.folded, expanded: () => [], joins: b => b.d.joinSkeleton, critical: b => b.d.criticalSkeleton, compact: () => [] };
        for (const mode of P.actual ? ['actualRows', 'estimatedRows'] : ['actualRows'])
            for (const name in folds)
                for (const b of blocks) {
                    b.folded = new Set(folds[name](b));
                    b.hidden = new Set(name === 'compact' ? b.d.compact : []);
                    const l = layout(b, P.actual && mode === 'estimatedRows');
                    out.push({
                        statement: b.d.index, mode: mode, folds: name, width: l.width, height: l.height,
                        nodes: l.nodes.map(n => [n.op ? (n.stub ? 'stub:' : '') + n.op.id : null, n.column, n.row, r2(n.left), r2(n.top)]),
                        arrows: l.arrows.map(a => [(a.child.stub ? 'stub:' : '') + a.child.op.id, a.strokeWidth, a.headCovered, a.points.map(p => [r2(p[0]), r2(p[1])]), r2(a.tipX), r2(a.tipY), a.toggle ? [r2(a.toggle[0]), r2(a.toggle[1])] : null, a.hiddenAt ? [r2(a.hiddenAt[0]), r2(a.hiddenAt[1])] : null])
                    });
                }
        // Runs the rest once: tooltips, menu and its commands, grid
        let tips = 0, figures = 0;
        for (const b of blocks) {
            b.folded = new Set();
            b.hidden = new Set();
            relayout(b);
            for (const n of b.layout.nodes) { buildTip(n, 900, false); tips++; }
            for (const op of b.d.ops) if (op.stub) { buildTip(new Node(b, op, op.stub), 900, false); tips++; }
            for (const n of b.figureTips) if (n) { buildTip(n, 900, false); figures++; }
        }
        for (const r of P.grid ? P.grid.rows : []) for (const t of r.tips) if (t !== null) { buildTip(figureNode(t), 900, false); figures++; }
        restack();
        showMenu(10, 10);
        for (const item of P.menu) { const state = itemState(item.command); if (state.visible && state.enabled) state.run(); }
        closeMenu();
        gridRows.forEach((r, i) => goToStatement(i));
        for (const r of P.grid ? P.grid.rows : []) if (r.sql) { showSql(r.sql, 10, 10); hideSql(); }
        paint();
        const pre = document.createElement('pre');
        pre.id = 'dump';
        pre.textContent = JSON.stringify({ layouts: out, sized: sized, tips: tips, figures: figures, menu: P.menu.length, grid: gridRows.length, current: gridCurrent });
        document.body.appendChild(pre);
    });
})();
