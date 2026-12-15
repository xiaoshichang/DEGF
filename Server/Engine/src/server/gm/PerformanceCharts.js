'use strict';
const $ = id => document.getElementById(id);
const minute = 60000;
const metrics = [
    {key:'cpuUsagePercent', title:'CPU 使用率', unit:'%', divisor:1, color:'#315bd4', side:'left'},
    {key:'workingSetBytes', title:'工作集内存', unit:'MiB', divisor:1048576, color:'#b9580a', side:'right'},
    {key:'onlineCount', role:'Login', title:'在线人数', unit:'人', divisor:1, color:'#008271', side:'count'},
    {key:'sessionCount', role:'Gate', title:'Session 数量', unit:'个', divisor:1, color:'#008271', side:'count'},
    {key:'entityCount', role:'Game', title:'Entity 数量', unit:'个', divisor:1, color:'#008271', side:'count'},
    {key:'avatarCount', role:'Game', title:'Avatar 数量', unit:'个', divisor:1, color:'#8a47bf', side:'count', dash:[6,4]},
    {key:'spaceCount', role:'Game', title:'Space 数量', unit:'个', divisor:1, color:'#d33162', side:'count', dash:[2,4]}
];
const panels = new Map();
const pad = n => String(n).padStart(2, '0');
function time(ms, seconds = true)
{
    const d = new Date(ms);
    return pad(d.getHours()) + ':' + pad(d.getMinutes()) + (seconds ? ':' + pad(d.getSeconds()) : '');
}
function date(ms)
{
    const d = new Date(ms);
    return [d.getFullYear(),pad(d.getMonth()+1),pad(d.getDate())].join('-');
}
function stamp(ms)
{
    return date(ms) + ' ' + time(ms, false);
}
function element(parent, tag, text, className)
{
    const node = document.createElement(tag);
    if (text != null) node.textContent = text;
    if (className) node.className = className;
    parent.append(node);
    return node;
}
let minutes = 60, end = 0, revision = 0, startTime = 0, endTime = 0;
let samplesByNode = new Map(), request;
const fmt = (s, v) => s.side === 'count' ? String(v) : v.toFixed(2);
function label(parent, s)
{
    const name = element(parent, 'span', null, 'name');
    name.style.setProperty('--color', s.color);
    const line = element(name, 'i');
    if (s.dash) line.style.background = 'repeating-linear-gradient(90deg,currentColor 0 ' + s.dash[0] + 'px,transparent 0 ' +
        (s.dash[0] + s.dash[1]) + 'px)';
    line.style.color = 'var(--color)';
    name.append(s.title);
    return name;
}
function setup(canvas)
{
    const ratio = window.devicePixelRatio || 1;
    canvas.width = Math.round(canvas.clientWidth * ratio);
    canvas.height = Math.round(canvas.clientHeight * ratio);
    const ctx = canvas.getContext('2d');
    ctx.scale(ratio, ratio);
    return ctx;
}
function nearest(points, target)
{
    let a = 0, b = points.length;
    while (a < b)
    {
        const mid = (a + b) >> 1;
        if (points[mid].timestampMs < target) a = mid + 1;
        else b = mid;
    }
    const before = points[a-1], after = points[a];
    return !after || (before && target - before.timestampMs < after.timestampMs - target) ? before : after;
}

function summarize(metric, samples)
{
    let count = 0, sum = 0, min = Infinity, max = 0, last;
    for (const sample of samples)
    {
        if (!Number.isFinite(sample[metric.key])) continue;
        const v = sample[metric.key] / metric.divisor;
        min = Math.min(min, v);
        max = Math.max(max, v);
        sum += v;
        count++;
        last = sample;
    }
    return {...metric, samples, min, max, last, mean:count ? sum / count : null};
}

function createPanel(id)
{
    const panel = $('node').content.firstElementChild.cloneNode(true);
    const ui = name => panel.querySelector('.' + name);
    $('panels').append(panel);
    ui('title').textContent = id;
    ui('chart').setAttribute('aria-label', id + ' 性能曲线');
    panel.querySelector('table').setAttribute('aria-label', id + ' 性能指标');
    const hidden = new Set();
    const shown = s => !hidden.has(s.key);
    const value = (s, p) => p[s.key] / s.divisor;
    let series = [], axes;
    function update(nextSeries)
    {
        series = nextSeries;
        renderTable();
    }

    function curve(ctx, s, x, y)
    {
        ctx.setLineDash(s.dash || []);
        ctx.lineWidth = 1.8;
        ctx.lineJoin = 'round';
        ctx.strokeStyle = ctx.fillStyle = s.color;
        ctx.beginPath();
        let last;
        for (const p of s.samples)
        {
            if (!Number.isFinite(p[s.key]))
            {
                last = undefined;
                continue;
            }
            const px = x(p.timestampMs), py = y(value(s, p));
            if (!last || p.timestampMs - last > 15000)
            {
                ctx.moveTo(px, py);
                ctx.fillRect(px - 1, py - 1, 2.5, 2.5);
            }
            else ctx.lineTo(px, py);
            last = p.timestampMs;
        }
        ctx.stroke();
    }
    function draw()
    {
        if (!endTime) return;
        const ctx = setup(ui('chart'));
        setup(ui('guide'));
        ui('tooltip').hidden = true;
        const w = ui('chart').clientWidth, h = ui('chart').clientHeight;
        const left = 47, right = w - 94, bottom = h - 30, top = 31;
        const active = series.filter(shown);
        const populated = active.filter(s => s.last);
        ui('legend').replaceChildren();
        for (const s of series)
        {
            const name = label(ui('legend'), s);
            name.append(' (' + s.unit + ')');
            name.classList.toggle('off', !shown(s));
        }
        ui('empty').hidden = populated.length > 0;
        ui('empty').textContent = active.length ? '所选时间内暂无采样' : '请在下方开启指标曲线';
        const x = t => left + (t - startTime) / (endTime - startTime) * (right - left);
        const y = (s, v) => bottom - v / s.ceiling * (bottom - top);
        axes = {x, y, left, right, bottom, top};
        ctx.font = '12px system-ui';
        const scales = new Map();
        for (const s of active)
        {
            if (scales.has(s.side)) continue;
            const isCount = s.side === 'count';
            const pos = s.side === 'left' ? left - 7 : right + (isCount ? 54 : 7);
            const color = isCount ? '#476078' : s.color;
            const align = s.side === 'left' ? 'right' : 'left';
            scales.set(s.side, {pos, color, align, ceiling:s.ceiling});
            ctx.fillStyle = color;
            ctx.textAlign = align;
            ctx.fillText(isCount ? (s.unit === '人' ? '人数' : '数量') : s.unit, pos, 15);
        }
        ctx.lineWidth = 1;
        for (let i = 0; i <= 5; i++)
        {
            const height = bottom - (bottom - top) * i / 5;
            ctx.strokeStyle = '#e6ebf1';
            ctx.beginPath();
            ctx.moveTo(left, height);
            ctx.lineTo(right, height);
            ctx.stroke();
            for (const scale of scales.values())
            {
                ctx.fillStyle = scale.color;
                ctx.textAlign = scale.align;
                const tick = scale.ceiling * i / 5;
                ctx.fillText(String(+tick.toFixed(2)), scale.pos, height + 4, 39);
            }
        }
        ctx.fillStyle = '#62748d';
        const ticks = w > 840 ? 8 : w > 520 ? 5 : 3;
        ctx.textAlign = 'center';
        for (let i = 0; i <= ticks; i++)
        {
            const t = startTime + (endTime - startTime) * i / ticks;
            ctx.fillText(time(t, false), x(t), bottom + 23);
        }
        for (const s of populated) curve(ctx, s, x, v => y(s, v));
    }
    function clearGuide()
    {
        const canvas = ui('guide');
        canvas.getContext('2d').clearRect(0, 0, canvas.clientWidth, canvas.clientHeight);
        ui('tooltip').hidden = true;
    }
    ui('guide').onpointerleave = () => panels.forEach(p => p.clearGuide());
    ui('guide').onpointermove = e =>
    {
        if (!axes) return;
        const {left,right,top,bottom} = axes;
        panels.forEach(p => p.clearGuide());
        if (e.offsetX < left || e.offsetX > right || e.offsetY < top || e.offsetY > bottom) return;
        const target = startTime + (e.offsetX - left) / (right - left) * (endTime - startTime);
        panels.forEach(p => p.showGuide(target));
    };
    function showGuide(target)
    {
        if (!axes) return;
        const {x,y,right,top,bottom} = axes;
        const px = x(target);
        const ctx = ui('guide').getContext('2d');
        ctx.fillStyle = '#91a1b8';
        ctx.fillRect(px, top, 1, bottom - top);
        const tip = ui('tooltip');
        tip.replaceChildren();
        element(tip, 'strong', date(target) + ' ' + time(target));
        for (const s of series.filter(shown))
        {
            const p = nearest(s.samples, target);
            if (!p || !Number.isFinite(p[s.key]) || Math.abs(p.timestampMs - target) > 7500) continue;
            const row = element(tip, 'div', null, 'row');
            label(row, s);
            element(row, 'b', fmt(s, value(s, p)) + ' ' + s.unit);
            ctx.fillStyle = s.color;
            ctx.beginPath();
            ctx.arc(x(p.timestampMs), y(s, value(s, p)), 3.5, 0, 2 * Math.PI);
            ctx.fill();
        }
        if (tip.childElementCount === 1) return;
        tip.hidden = false;
        tip.style.top = '10px';
        tip.style.left = Math.max(0, px + tip.offsetWidth + 16 > right ? px - tip.offsetWidth - 10 : px + 10) + 'px';
    }
    const observer = new ResizeObserver(draw);
    observer.observe(ui('plot'));

    function updateVisibility()
    {
        ui('count').textContent = series.filter(shown).length + ' / ' + series.length + ' 可见';
        ui('toggle').textContent = series.every(shown) ? '全部隐藏' : '全部显示';
        ui('toggle').setAttribute('aria-label', id + ' ' + ui('toggle').textContent);
        draw();
    }
    function renderTable()
    {
        ui('rows').replaceChildren();
        for (const s of series)
        {
            const row = element(ui('rows'), 'tr');
            label(element(row, 'td'), s);
            const input = element(element(row, 'td'), 'input');
            input.type = 'checkbox';
            input.checked = shown(s);
            input.style.setProperty('--color', s.color);
            input.setAttribute('aria-label', '显示 ' + id + ' ' + s.title);
            input.onchange = () =>
            {
                if (input.checked) hidden.delete(s.key);
                else hidden.add(s.key);
                updateVisibility();
            };
            const canvas = element(element(row, 'td'), 'canvas');
            const {last, min} = s;
            if (last)
            {
                const width = canvas.clientWidth - 4;
                curve(setup(canvas), s, t => 2 + (t - startTime) / (endTime - startTime) * width,
                    v => s.max === min ? 14 : 25 - 22 * (v - min) / (s.max - min));
            }
            element(row, 'td', last ? fmt(s, value(s, last)) : '—');
            element(row, 'td', last ? s.mean.toFixed(2) : '—');
            element(row, 'td', last ? fmt(s, s.max) : '—');
            element(row, 'td', last ? time(last.timestampMs) : '—');
        }
        updateVisibility();
    }
    ui('toggle').onclick = () =>
    {
        const hide = series.every(shown);
        hidden.clear();
        if (hide) for (const s of series) hidden.add(s.key);
        renderTable();
    };

    function remove()
    {
        observer.disconnect();
        panel.remove();
    }
    return {update, clearGuide, showGuide, remove};
}

function renderNodes(nodes)
{
    for (const [id, panel] of panels)
    {
        if (samplesByNode.has(id)) continue;
        panel.remove();
        panels.delete(id);
    }
    // A given height has the same meaning for the same metric across all node charts.
    const rows = [];
    const maxima = new Map();
    for (const [id, samples] of samplesByNode)
    {
        const role = nodes[id]?.role;
        const series = metrics.filter(m => !m.role || m.role === role || (!role && samples.some(p => m.key in p)))
            .map(metric => summarize(metric, samples));
        rows.push({id, series});
        for (const s of series)
        {
            const axis = s.role || s.key;
            maxima.set(axis, Math.max(maxima.get(axis) || 0, s.max));
        }
    }
    const ceilings = new Map();
    for (const [axis, max] of maxima)
    {
        const base = 10 ** Math.floor(Math.log10(Math.max(max, 0.05) / 5));
        const step = [1,2,2.5,5,10].find(n => n * base * 5 >= max) * base;
        const count = axis !== 'cpuUsagePercent' && axis !== 'workingSetBytes';
        ceilings.set(axis, (count ? Math.ceil(step) : step) * 5);
    }
    for (const {id, series} of rows)
    {
        for (const s of series) s.ceiling = ceilings.get(s.role || s.key);
        if (!panels.has(id)) panels.set(id, createPanel(id));
        panels.get(id).update(series);
    }
}
