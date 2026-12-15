function merge(data, nodes)
{
    // A changed minute may include earlier rows already shown in the browser.
    const grouped = new Map(Object.keys(nodes).map(id => [id, new Map()]));
    function add(p)
    {
        if (p.timestampMs < data.start || p.timestampMs > data.end) return;
        if (!grouped.has(p.serverId)) grouped.set(p.serverId, new Map());
        grouped.get(p.serverId).set(p.timestampMs, p);
    }
    if (data.incremental) for (const samples of samplesByNode.values()) for (const p of samples) add(p);
    for (const p of data.samples) add(p);
    samplesByNode = new Map();
    for (const [id, points] of grouped)
    {
        samplesByNode.set(id, Array.from(points.values()).sort((a,b) => a.timestampMs - b.timestampMs));
    }
    revision = data.revision;
    startTime = data.start;
    endTime = data.end;
    $('range').textContent = stamp(startTime) + ' — ' + stamp(endTime) + ' · 本地时间';
    renderNodes(nodes);
}

async function get(url, signal)
{
    const response = await fetch(url, {signal, cache:'no-store'});
    if (!response.ok) throw new Error(String(response.status));
    return response.json();
}
async function load(reset = false)
{
    if (request && !reset) return;
    request?.abort();
    const controller = new AbortController();
    request = controller;
    if (reset)
    {
        revision = 0;
        $('status').textContent = '正在读取数据…';
        $('dot').className = '';
    }
    const params = new URLSearchParams({minutes});
    if (end) params.set('end', end);
    if (revision) params.set('since', revision);
    try
    {
        const [config, data] = await Promise.all([
            get('/api/performance', controller.signal),
            get('/api/performance/history?' + params, controller.signal)
        ]);
        if (request !== controller) return;
        if (!data.incremental || data.samples.length || data.end !== endTime) merge(data, config.nodes);
        else revision = data.revision;
        $('dot').className = config.enabled && !end ? 'live' : '';
        const mode = end ? '历史回看' : config.enabled ? '自动更新' : '采集已关闭';
        $('status').textContent = mode + ' · ' + time(Date.now()) + ' 已更新';
    }
    catch (error)
    {
        if (controller.signal.aborted) return;
        $('dot').className = 'error';
        $('status').textContent = '更新失败 · 1 分钟后重试';
        if (!endTime) document.querySelectorAll('.empty').forEach(node => node.textContent = '无法读取性能数据');
        console.error(error);
    }
    finally
    {
        if (request === controller) request = null;
    }
}
const options = document.querySelectorAll('[data-min]');
for (const button of options)
{
    button.onclick = () =>
    {
        minutes = Number(button.dataset.min);
        for (const other of options) other.setAttribute('aria-pressed', String(button === other));
        load(true);
    };
}
$('history').onclick = () =>
{
    const now = Date.now();
    $('until').max = stamp(now).replace(' ', 'T');
    $('until').value = stamp(end || now).replace(' ', 'T');
    $('picker').showModal();
};
$('cancel').onclick = () => $('picker').close();
$('form').onsubmit = event =>
{
    event.preventDefault();
    end = new Date($('until').value).getTime();
    $('picker').close();
    $('back').hidden = false;
    load(true);
};
$('back').onclick = () =>
{
    end = 0;
    $('back').hidden = true;
    load(true);
};
load(true);
setInterval(() => load(), minute);
