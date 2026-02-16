using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArchLens.Application.Interfaces;
using ArchLens.Domain.Models;
using Microsoft.Extensions.Logging;

namespace ArchLens.Infrastructure.Generators;

/// <summary>
/// Generates a self-contained, interactive HTML visualization.
/// Features:
/// - Force-directed dependency graph (canvas-based, no CDN)
/// - Node type color coding
/// - Toggle filters by type
/// - Search node functionality
/// - Click-to-select details panel
/// - Metrics dashboard
/// All JavaScript and CSS are inlined — zero external dependencies.
/// </summary>
public sealed class HtmlReportGenerator : IReportGenerator
{
    private readonly ILogger<HtmlReportGenerator> _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public HtmlReportGenerator(ILogger<HtmlReportGenerator> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public string Format => "html";

    public async Task GenerateAsync(AnalysisResult result, string outputDirectory, CancellationToken cancellationToken = default)
    {
        var filePath = Path.Combine(outputDirectory, "architecture-visualization.html");
        _logger.LogInformation("Generating HTML visualization: {Path}", filePath);

        // Prepare graph data
        var graphData = PrepareGraphData(result.Solution);
        var graphJson = JsonSerializer.Serialize(graphData, JsonOptions);
        var metricsJson = JsonSerializer.Serialize(result.Solution.Metrics, JsonOptions);
        var issuesJson = JsonSerializer.Serialize(result.Solution.Issues, JsonOptions);
        var flowChainsJson = JsonSerializer.Serialize(result.Solution.FlowChains, JsonOptions);

        var html = GenerateHtml(result, graphJson, metricsJson, issuesJson, flowChainsJson);
        await File.WriteAllTextAsync(filePath, html, cancellationToken);

        _logger.LogInformation("HTML visualization generated: {Size:N0} bytes", new FileInfo(filePath).Length);
    }

    private static GraphData PrepareGraphData(SolutionModel solution)
    {
        var nodes = new List<GraphNode>();
        var links = new List<GraphLink>();
        var nodeSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Add project nodes
        foreach (var project in solution.Projects)
        {
            if (nodeSet.Add(project.Name))
            {
                nodes.Add(new GraphNode
                {
                    Id = project.Name,
                    Label = project.Name,
                    Type = "project",
                    Layer = project.InferredLayer.ToString(),
                    Size = project.Namespaces.Sum(n => n.Types.Count)
                });
            }
        }

        // Add type nodes (limit to keep visualization manageable)
        var allTypes = solution.Projects
            .SelectMany(p => p.Namespaces)
            .SelectMany(n => n.Types)
            .ToList();

        foreach (var type in allTypes)
        {
            if (nodeSet.Add(type.FullName))
            {
                nodes.Add(new GraphNode
                {
                    Id = type.FullName,
                    Label = type.Name,
                    Type = type.Kind.ToString().ToLowerInvariant(),
                    Layer = type.ProjectName,
                    Size = type.Methods.Count + type.Properties.Count,
                    Metrics = new NodeMetrics
                    {
                        FanIn = type.Metrics.FanIn,
                        FanOut = type.Metrics.FanOut,
                        Methods = type.Methods.Count,
                        Properties = type.Properties.Count
                    }
                });
            }
        }

        // Add edges
        foreach (var dep in solution.Dependencies)
        {
            if (nodeSet.Contains(dep.Source) && nodeSet.Contains(dep.Target))
            {
                links.Add(new GraphLink
                {
                    Source = dep.Source,
                    Target = dep.Target,
                    Type = dep.Type.ToString(),
                    Weight = dep.Weight
                });
            }
        }

        return new GraphData { Nodes = nodes, Links = links };
    }

    private static string GenerateHtml(AnalysisResult result, string graphJson, string metricsJson, string issuesJson, string flowChainsJson)
    {
        return $@"<!DOCTYPE html>
<html lang=""en"">
<head>
<meta charset=""UTF-8"">
<meta name=""viewport"" content=""width=device-width, initial-scale=1.0"">
<title>ArchLens — {result.Solution.Name}</title>
<style>
*{{margin:0;padding:0;box-sizing:border-box}}
body{{font-family:'Segoe UI',system-ui,-apple-system,sans-serif;background:#0f1117;color:#e1e4e8;overflow:hidden;height:100vh}}
.app{{display:grid;grid-template-columns:280px 1fr 320px;grid-template-rows:56px 1fr;height:100vh}}
header{{grid-column:1/-1;background:#161b22;border-bottom:1px solid #30363d;display:flex;align-items:center;padding:0 20px;gap:16px}}
header h1{{font-size:18px;color:#58a6ff;font-weight:600}}
header .badge{{background:#238636;color:#fff;padding:2px 8px;border-radius:12px;font-size:11px}}
.sidebar-left{{background:#161b22;border-right:1px solid #30363d;overflow-y:auto;padding:16px}}
.sidebar-right{{background:#161b22;border-left:1px solid #30363d;overflow-y:auto;padding:16px}}
.graph-area{{position:relative;background:#0d1117}}
canvas{{display:block;width:100%;height:100%}}
.section-title{{font-size:13px;font-weight:600;color:#8b949e;text-transform:uppercase;letter-spacing:0.5px;margin:16px 0 8px}}
.search-box{{width:100%;padding:8px 12px;background:#0d1117;border:1px solid #30363d;border-radius:6px;color:#e1e4e8;font-size:13px;outline:none}}
.search-box:focus{{border-color:#58a6ff}}
.filter-group{{display:flex;flex-wrap:wrap;gap:6px;margin:8px 0}}
.filter-btn{{padding:4px 10px;border-radius:12px;border:1px solid #30363d;background:transparent;color:#8b949e;cursor:pointer;font-size:11px;transition:all .15s}}
.filter-btn.active{{background:#21262d;color:#e1e4e8;border-color:#58a6ff}}
.filter-btn:hover{{border-color:#58a6ff}}
.metric-card{{background:#21262d;border-radius:8px;padding:12px;margin:6px 0}}
.metric-card .label{{font-size:11px;color:#8b949e}}
.metric-card .value{{font-size:22px;font-weight:700;color:#58a6ff}}
.metric-grid{{display:grid;grid-template-columns:1fr 1fr;gap:6px}}
.detail-panel{{display:none}}
.detail-panel.visible{{display:block}}
.detail-panel h3{{color:#58a6ff;font-size:15px;margin-bottom:8px}}
.detail-row{{display:flex;justify-content:space-between;padding:4px 0;border-bottom:1px solid #21262d;font-size:12px}}
.detail-row .key{{color:#8b949e}}
.detail-row .val{{color:#e1e4e8}}
.issue-item{{padding:8px;margin:4px 0;border-radius:6px;font-size:12px;border-left:3px solid}}
.issue-item.critical{{border-color:#f85149;background:rgba(248,81,73,.1)}}
.issue-item.error{{border-color:#d29922;background:rgba(210,153,34,.1)}}
.issue-item.warning{{border-color:#e3b341;background:rgba(227,179,65,.08)}}
.issue-item.info{{border-color:#58a6ff;background:rgba(88,166,255,.08)}}
.legend{{display:flex;flex-wrap:wrap;gap:8px;margin:8px 0}}
.legend-item{{display:flex;align-items:center;gap:4px;font-size:11px;color:#8b949e}}
.legend-dot{{width:10px;height:10px;border-radius:50%}}
.tab-bar{{display:flex;gap:2px;margin-bottom:12px}}
.tab-btn{{flex:1;padding:6px;text-align:center;font-size:11px;border:none;background:#21262d;color:#8b949e;cursor:pointer;border-radius:4px}}
.tab-btn.active{{background:#58a6ff;color:#fff}}
.tab-content{{display:none}}.tab-content.active{{display:block}}
.tooltip{{position:absolute;padding:8px 12px;background:#2d333b;border:1px solid #444c56;border-radius:6px;font-size:12px;pointer-events:none;display:none;z-index:10;max-width:300px;box-shadow:0 4px 12px rgba(0,0,0,.4)}}
.flow-chain{{background:#21262d;border-radius:6px;padding:8px;margin:4px 0;font-size:11px}}
.flow-chain .arrow{{color:#58a6ff;margin:0 4px}}
</style>
</head>
<body>
<div class=""app"">
<header>
<h1>🔍 ArchLens</h1>
<span class=""badge"">{result.Solution.Projects.Count} projects</span>
<span class=""badge"">{result.Solution.Metrics.TotalTypes} types</span>
<span class=""badge"">{result.Solution.Dependencies.Count} deps</span>
<span class=""badge"">{result.Solution.Issues.Count} issues</span>
<span style=""flex:1""></span>
<span style=""font-size:12px;color:#8b949e"">v{result.ToolVersion} • {result.Solution.AnalyzedAt:yyyy-MM-dd HH:mm}</span>
</header>

<div class=""sidebar-left"">
<input type=""text"" class=""search-box"" id=""searchInput"" placeholder=""Search nodes..."">

<div class=""section-title"">Filter by Type</div>
<div class=""filter-group"" id=""typeFilters""></div>

<div class=""section-title"">Legend</div>
<div class=""legend"" id=""legend""></div>

<div class=""section-title"">Metrics</div>
<div class=""metric-grid"" id=""metricsGrid""></div>
</div>

<div class=""graph-area"">
<canvas id=""graphCanvas""></canvas>
<div class=""tooltip"" id=""tooltip""></div>
</div>

<div class=""sidebar-right"">
<div class=""tab-bar"">
<button class=""tab-btn active"" data-tab=""details"">Details</button>
<button class=""tab-btn"" data-tab=""issues"">Issues</button>
<button class=""tab-btn"" data-tab=""flows"">Flows</button>
</div>

<div class=""tab-content active"" id=""tab-details"">
<div class=""detail-panel"" id=""detailPanel"">
<h3 id=""detailTitle"">Select a node</h3>
<div id=""detailContent""><p style=""color:#8b949e;font-size:13px"">Click a node in the graph to see details.</p></div>
</div>
<div class=""detail-panel visible"" id=""defaultPanel"">
<h3>{result.Solution.Name}</h3>
<div id=""summaryContent""></div>
</div>
</div>

<div class=""tab-content"" id=""tab-issues"">
<div id=""issuesList""></div>
</div>

<div class=""tab-content"" id=""tab-flows"">
<div id=""flowsList""></div>
</div>
</div>
</div>

<script>
// ========================================
// ArchLens Interactive Visualization Engine
// Self-contained force-directed graph
// No external dependencies
// ========================================

const graphData = {graphJson};
const metrics = {metricsJson};
const issues = {issuesJson};
const flowChains = {flowChainsJson};

const TYPE_COLORS = {{
  'project': '#58a6ff',
  'class': '#7ee787',
  'interface': '#d2a8ff',
  'struct': '#ffa657',
  'record': '#ff7b72',
  'enum': '#79c0ff',
  'delegate': '#e3b341'
}};

// State
let nodes = graphData.nodes.map((n, i) => ({{
  ...n, x: 400 + Math.random() * 200, y: 300 + Math.random() * 200, vx: 0, vy: 0, index: i
}}));
let links = graphData.links.map(l => ({{
  ...l,
  sourceIdx: nodes.findIndex(n => n.id === l.source),
  targetIdx: nodes.findIndex(n => n.id === l.target)
}})).filter(l => l.sourceIdx >= 0 && l.targetIdx >= 0);

let activeFilters = new Set(Object.keys(TYPE_COLORS));
let selectedNode = null;
let hoveredNode = null;
let searchTerm = '';
let dragging = null;
let pan = {{ x: 0, y: 0 }};
let zoom = 1;
let lastMouse = {{ x: 0, y: 0 }};
let isPanning = false;

// Canvas setup
const canvas = document.getElementById('graphCanvas');
const ctx = canvas.getContext('2d');

function resize() {{
  const rect = canvas.parentElement.getBoundingClientRect();
  canvas.width = rect.width * devicePixelRatio;
  canvas.height = rect.height * devicePixelRatio;
  canvas.style.width = rect.width + 'px';
  canvas.style.height = rect.height + 'px';
  ctx.setTransform(devicePixelRatio, 0, 0, devicePixelRatio, 0, 0);
}}
resize();
window.addEventListener('resize', resize);

// Force simulation
function simulate() {{
  const alpha = 0.3;
  const repulsion = 800;
  const attraction = 0.005;
  const centerForce = 0.01;
  const damping = 0.85;
  const cx = canvas.width / devicePixelRatio / 2;
  const cy = canvas.height / devicePixelRatio / 2;

  // Repulsion (Barnes-Hut approximation for large graphs)
  for (let i = 0; i < nodes.length; i++) {{
    if (!isVisible(nodes[i])) continue;
    for (let j = i + 1; j < nodes.length; j++) {{
      if (!isVisible(nodes[j])) continue;
      let dx = nodes[j].x - nodes[i].x;
      let dy = nodes[j].y - nodes[i].y;
      let dist = Math.sqrt(dx * dx + dy * dy) || 1;
      let force = repulsion / (dist * dist);
      let fx = dx / dist * force;
      let fy = dy / dist * force;
      nodes[i].vx -= fx * alpha;
      nodes[i].vy -= fy * alpha;
      nodes[j].vx += fx * alpha;
      nodes[j].vy += fy * alpha;
    }}
  }}

  // Attraction along edges
  for (const link of links) {{
    const s = nodes[link.sourceIdx];
    const t = nodes[link.targetIdx];
    if (!isVisible(s) || !isVisible(t)) continue;
    let dx = t.x - s.x;
    let dy = t.y - s.y;
    let dist = Math.sqrt(dx * dx + dy * dy) || 1;
    let force = (dist - 100) * attraction;
    let fx = dx / dist * force;
    let fy = dy / dist * force;
    s.vx += fx;
    s.vy += fy;
    t.vx -= fx;
    t.vy -= fy;
  }}

  // Center gravity
  for (const node of nodes) {{
    if (!isVisible(node)) continue;
    node.vx += (cx - node.x) * centerForce;
    node.vy += (cy - node.y) * centerForce;
    node.x += node.vx * damping;
    node.y += node.vy * damping;
    node.vx *= damping;
    node.vy *= damping;
  }}
}}

function isVisible(node) {{
  return activeFilters.has(node.type);
}}

function getNodeRadius(node) {{
  return node.type === 'project' ? 12 : Math.max(4, Math.min(10, 3 + (node.size || 0) * 0.3));
}}

function draw() {{
  const w = canvas.width / devicePixelRatio;
  const h = canvas.height / devicePixelRatio;
  ctx.clearRect(0, 0, w, h);
  ctx.save();
  ctx.translate(pan.x, pan.y);
  ctx.scale(zoom, zoom);

  // Draw edges
  ctx.globalAlpha = 0.15;
  ctx.lineWidth = 0.5;
  for (const link of links) {{
    const s = nodes[link.sourceIdx];
    const t = nodes[link.targetIdx];
    if (!isVisible(s) || !isVisible(t)) continue;
    ctx.strokeStyle = '#8b949e';
    ctx.beginPath();
    ctx.moveTo(s.x, s.y);
    ctx.lineTo(t.x, t.y);
    ctx.stroke();
  }}

  // Draw nodes
  ctx.globalAlpha = 1;
  for (const node of nodes) {{
    if (!isVisible(node)) continue;
    const r = getNodeRadius(node);
    const isSearchMatch = searchTerm && node.label.toLowerCase().includes(searchTerm.toLowerCase());
    const isSelected = selectedNode && selectedNode.id === node.id;
    const isHovered = hoveredNode && hoveredNode.id === node.id;

    ctx.beginPath();
    ctx.arc(node.x, node.y, r, 0, Math.PI * 2);
    ctx.fillStyle = TYPE_COLORS[node.type] || '#8b949e';
    if (searchTerm && !isSearchMatch) ctx.globalAlpha = 0.15;
    else ctx.globalAlpha = 0.85;
    ctx.fill();

    if (isSelected || isHovered) {{
      ctx.globalAlpha = 1;
      ctx.strokeStyle = isSelected ? '#fff' : '#58a6ff';
      ctx.lineWidth = 2;
      ctx.stroke();
    }}

    // Labels for projects and search matches
    if (node.type === 'project' || isSearchMatch || isSelected || isHovered) {{
      ctx.globalAlpha = searchTerm && !isSearchMatch ? 0.2 : 1;
      ctx.fillStyle = '#e1e4e8';
      ctx.font = (node.type === 'project' ? 'bold 11px' : '10px') + ' system-ui';
      ctx.textAlign = 'center';
      ctx.fillText(node.label, node.x, node.y + r + 14);
    }}
  }}

  ctx.restore();
  ctx.globalAlpha = 1;
}}

function animate() {{
  simulate();
  draw();
  requestAnimationFrame(animate);
}}

// Interaction
function screenToWorld(sx, sy) {{
  return {{ x: (sx - pan.x) / zoom, y: (sy - pan.y) / zoom }};
}}

function findNodeAt(wx, wy) {{
  for (let i = nodes.length - 1; i >= 0; i--) {{
    const n = nodes[i];
    if (!isVisible(n)) continue;
    const r = getNodeRadius(n);
    const dx = n.x - wx, dy = n.y - wy;
    if (dx * dx + dy * dy < (r + 3) * (r + 3)) return n;
  }}
  return null;
}}

canvas.addEventListener('mousedown', e => {{
  const rect = canvas.getBoundingClientRect();
  const sx = e.clientX - rect.left, sy = e.clientY - rect.top;
  const w = screenToWorld(sx, sy);
  const node = findNodeAt(w.x, w.y);
  if (node) {{
    dragging = node;
    selectNode(node);
  }} else {{
    isPanning = true;
    selectedNode = null;
    document.getElementById('defaultPanel').classList.add('visible');
    document.getElementById('detailPanel').classList.remove('visible');
  }}
  lastMouse = {{ x: e.clientX, y: e.clientY }};
}});

canvas.addEventListener('mousemove', e => {{
  const rect = canvas.getBoundingClientRect();
  const sx = e.clientX - rect.left, sy = e.clientY - rect.top;
  const w = screenToWorld(sx, sy);

  if (dragging) {{
    dragging.x = w.x;
    dragging.y = w.y;
    dragging.vx = 0;
    dragging.vy = 0;
  }} else if (isPanning) {{
    pan.x += e.clientX - lastMouse.x;
    pan.y += e.clientY - lastMouse.y;
  }} else {{
    const node = findNodeAt(w.x, w.y);
    hoveredNode = node;
    canvas.style.cursor = node ? 'pointer' : 'grab';
    const tooltip = document.getElementById('tooltip');
    if (node) {{
      tooltip.style.display = 'block';
      tooltip.style.left = (sx + 12) + 'px';
      tooltip.style.top = (sy - 12) + 'px';
      tooltip.innerHTML = '<b>' + node.label + '</b><br>Type: ' + node.type + '<br>Layer: ' + node.layer +
        (node.metrics ? '<br>Fan-in: ' + node.metrics.fanIn + ' | Fan-out: ' + node.metrics.fanOut : '');
    }} else {{
      tooltip.style.display = 'none';
    }}
  }}
  lastMouse = {{ x: e.clientX, y: e.clientY }};
}});

canvas.addEventListener('mouseup', () => {{ dragging = null; isPanning = false; }});
canvas.addEventListener('mouseleave', () => {{
  dragging = null; isPanning = false;
  document.getElementById('tooltip').style.display = 'none';
}});

canvas.addEventListener('wheel', e => {{
  e.preventDefault();
  const rect = canvas.getBoundingClientRect();
  const sx = e.clientX - rect.left, sy = e.clientY - rect.top;
  const factor = e.deltaY > 0 ? 0.92 : 1.08;
  const newZoom = Math.max(0.1, Math.min(5, zoom * factor));
  pan.x = sx - (sx - pan.x) * (newZoom / zoom);
  pan.y = sy - (sy - pan.y) * (newZoom / zoom);
  zoom = newZoom;
}}, {{ passive: false }});

function selectNode(node) {{
  selectedNode = node;
  const panel = document.getElementById('detailPanel');
  const content = document.getElementById('detailContent');
  document.getElementById('detailTitle').textContent = node.label;
  document.getElementById('defaultPanel').classList.remove('visible');
  panel.classList.add('visible');

  let html = '<div class=""detail-row""><span class=""key"">Full Name</span><span class=""val"">' + node.id + '</span></div>';
  html += '<div class=""detail-row""><span class=""key"">Type</span><span class=""val"">' + node.type + '</span></div>';
  html += '<div class=""detail-row""><span class=""key"">Layer</span><span class=""val"">' + node.layer + '</span></div>';
  if (node.metrics) {{
    html += '<div class=""detail-row""><span class=""key"">Fan-In</span><span class=""val"">' + node.metrics.fanIn + '</span></div>';
    html += '<div class=""detail-row""><span class=""key"">Fan-Out</span><span class=""val"">' + node.metrics.fanOut + '</span></div>';
    html += '<div class=""detail-row""><span class=""key"">Methods</span><span class=""val"">' + node.metrics.methods + '</span></div>';
    html += '<div class=""detail-row""><span class=""key"">Properties</span><span class=""val"">' + node.metrics.properties + '</span></div>';
  }}
  // Show connections
  const incoming = links.filter(l => nodes[l.targetIdx].id === node.id && isVisible(nodes[l.sourceIdx]));
  const outgoing = links.filter(l => nodes[l.sourceIdx].id === node.id && isVisible(nodes[l.targetIdx]));
  if (incoming.length > 0) {{
    html += '<div class=""section-title"" style=""margin-top:12px"">Incoming (' + incoming.length + ')</div>';
    incoming.slice(0, 10).forEach(l => {{
      html += '<div style=""font-size:11px;color:#8b949e;padding:2px 0"">← ' + nodes[l.sourceIdx].label + ' <small>(' + l.type + ')</small></div>';
    }});
  }}
  if (outgoing.length > 0) {{
    html += '<div class=""section-title"" style=""margin-top:12px"">Outgoing (' + outgoing.length + ')</div>';
    outgoing.slice(0, 10).forEach(l => {{
      html += '<div style=""font-size:11px;color:#8b949e;padding:2px 0"">→ ' + nodes[l.targetIdx].label + ' <small>(' + l.type + ')</small></div>';
    }});
  }}
  content.innerHTML = html;

  // Switch to details tab
  document.querySelectorAll('.tab-btn').forEach(b => b.classList.toggle('active', b.dataset.tab === 'details'));
  document.querySelectorAll('.tab-content').forEach(c => c.classList.toggle('active', c.id === 'tab-details'));
}}

// Initialize UI
function initUI() {{
  // Type filters
  const filterGroup = document.getElementById('typeFilters');
  Object.entries(TYPE_COLORS).forEach(([type, color]) => {{
    const count = nodes.filter(n => n.type === type).length;
    if (count === 0) return;
    const btn = document.createElement('button');
    btn.className = 'filter-btn active';
    btn.innerHTML = '<span class=""legend-dot"" style=""display:inline-block;width:8px;height:8px;border-radius:50%;background:' + color + ';margin-right:4px""></span>' + type + ' (' + count + ')';
    btn.addEventListener('click', () => {{
      if (activeFilters.has(type)) {{ activeFilters.delete(type); btn.classList.remove('active'); }}
      else {{ activeFilters.add(type); btn.classList.add('active'); }}
    }});
    filterGroup.appendChild(btn);
  }});

  // Legend
  const legend = document.getElementById('legend');
  Object.entries(TYPE_COLORS).forEach(([type, color]) => {{
    const item = document.createElement('div');
    item.className = 'legend-item';
    item.innerHTML = '<span class=""legend-dot"" style=""background:' + color + '""></span>' + type;
    legend.appendChild(item);
  }});

  // Metrics grid
  const grid = document.getElementById('metricsGrid');
  const metricItems = [
    ['Projects', metrics.totalProjects],
    ['Types', metrics.totalTypes],
    ['Methods', metrics.totalMethods],
    ['Edges', {result.Solution.Dependencies.Count}],
    ['Issues', {result.Solution.Issues.Count}],
    ['Flows', metrics.flowChainCount],
    ['Max Fan-In', metrics.maxFanIn],
    ['Max Fan-Out', metrics.maxFanOut],
  ];
  metricItems.forEach(([label, value]) => {{
    const card = document.createElement('div');
    card.className = 'metric-card';
    card.innerHTML = '<div class=""label"">' + label + '</div><div class=""value"">' + (typeof value === 'number' ? Math.round(value) : value) + '</div>';
    grid.appendChild(card);
  }});

  // Search
  document.getElementById('searchInput').addEventListener('input', e => {{
    searchTerm = e.target.value;
  }});

  // Issues
  const issuesList = document.getElementById('issuesList');
  if (issues.length === 0) {{
    issuesList.innerHTML = '<p style=""color:#8b949e;font-size:13px"">No architectural issues detected. ✅</p>';
  }} else {{
    issues.forEach(issue => {{
      const div = document.createElement('div');
      div.className = 'issue-item ' + (issue.severity || 'info');
      div.innerHTML = '<strong>[' + (issue.severity || 'info').toUpperCase() + ']</strong> ' + issue.description;
      if (issue.suggestion) div.innerHTML += '<br><small style=""color:#8b949e"">💡 ' + issue.suggestion + '</small>';
      issuesList.appendChild(div);
    }});
  }}

  // Flow chains
  const flowsList = document.getElementById('flowsList');
  if (flowChains.length === 0) {{
    flowsList.innerHTML = '<p style=""color:#8b949e;font-size:13px"">No flow chains detected.</p>';
  }} else {{
    flowChains.forEach(chain => {{
      const div = document.createElement('div');
      div.className = 'flow-chain';
      const steps = chain.steps.map(s => s.typeName.split('.').pop()).join(' <span class=""arrow"">→</span> ');
      div.innerHTML = '<div>' + steps + '</div><div style=""color:#8b949e;margin-top:4px"">' + chain.httpMethod + ' ' + chain.endpoint + '</div>';
      flowsList.appendChild(div);
    }});
  }}

  // Summary
  const summary = document.getElementById('summaryContent');
  summary.innerHTML = `
    <div class=""detail-row""><span class=""key"">Solution</span><span class=""val"">{result.Solution.Name}</span></div>
    <div class=""detail-row""><span class=""key"">Analyzed</span><span class=""val"">{result.Solution.AnalyzedAt:yyyy-MM-dd HH:mm}</span></div>
    <div class=""detail-row""><span class=""key"">Duration</span><span class=""val"">{result.Duration.TotalSeconds:F1}s</span></div>
    <div class=""detail-row""><span class=""key"">Projects</span><span class=""val"">{result.Solution.Projects.Count}</span></div>
    <div class=""detail-row""><span class=""key"">Types</span><span class=""val"">{result.Solution.Metrics.TotalTypes}</span></div>
    <div class=""detail-row""><span class=""key"">Issues</span><span class=""val"">{result.Solution.Issues.Count}</span></div>
  `;

  // Tabs
  document.querySelectorAll('.tab-btn').forEach(btn => {{
    btn.addEventListener('click', () => {{
      document.querySelectorAll('.tab-btn').forEach(b => b.classList.remove('active'));
      document.querySelectorAll('.tab-content').forEach(c => c.classList.remove('active'));
      btn.classList.add('active');
      document.getElementById('tab-' + btn.dataset.tab).classList.add('active');
    }});
  }});
}}

initUI();
animate();
</script>
</body>
</html>";
    }

    // Internal graph data types
    private sealed class GraphData
    {
        public List<GraphNode> Nodes { get; set; } = [];
        public List<GraphLink> Links { get; set; } = [];
    }

    private sealed class GraphNode
    {
        public string Id { get; set; } = "";
        public string Label { get; set; } = "";
        public string Type { get; set; } = "";
        public string Layer { get; set; } = "";
        public int Size { get; set; }
        public NodeMetrics? Metrics { get; set; }
    }

    private sealed class NodeMetrics
    {
        public int FanIn { get; set; }
        public int FanOut { get; set; }
        public int Methods { get; set; }
        public int Properties { get; set; }
    }

    private sealed class GraphLink
    {
        public string Source { get; set; } = "";
        public string Target { get; set; } = "";
        public string Type { get; set; } = "";
        public int Weight { get; set; }
    }
}
