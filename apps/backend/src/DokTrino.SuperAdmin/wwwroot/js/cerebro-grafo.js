// Grafo de notas de un cerebro (vista tipo Obsidian) con Apache ECharts.
// ECharts (~1 MB) se carga bajo demanda la primera vez que se abre un grafo.
// Nodos = notas (los "fantasma" son enlaces a notas que aun no existen); aristas = [[enlaces]].
// Clic en un nodo -> dotnet.invokeMethodAsync('AbrirNodoGrafo', id, fantasma).
// Fisica de fuerzas animada estilo Obsidian: los nodos flotan hasta acomodarse y se pueden
// arrastrar (los vecinos los siguen). Las notas se dibujan como esferas con sombra.
// filtrar() deja el grafo en modo busqueda: coincidencias en un color, sus vecinas en otro y el
// resto atras, apagado y sin reaccionar al puntero; mientras hay filtro los nodos quedan quietos.
// enfocar() centra un nodo.
// Clic derecho sobre un nodo: menu para abrirlo, ver sus relacionadas, fijarlo (se queda quieto
// mientras el resto flota) o cambiarle el color (se guarda en el servidor via dotnet.ColorNotaGrafo).
(function () {
    var cargando = null;
    var charts = new Map();

    // Paleta pastel de la marca (azul primario, dorado y crema del chrome).
    var COLOR_NOTA = '#a9d3f5';       // azul primario pastel
    var BORDE_NOTA = '#6fb1e8';
    var COLOR_FANTASMA = '#e4e1d6';   // crema (notas sin crear)
    var BORDE_FANTASMA = '#c9c3b0';
    var COLOR_COINCIDE = '#f6cf7e';   // dorado pastel
    var BORDE_COINCIDE = '#d9a23c';
    var COLOR_RELACION = '#7fbdf0';   // azul primario, un tono mas vivo
    var BORDE_RELACION = '#3f97df';
    var COLOR_APAGADO = '#ebe8df';
    var COLOR_LINEA = '#d6dbe6';

    // Colores pastel que se pueden asignar a una nota (relleno, borde).
    var COLORES_NOTA = [
        { n: 'Cielo', c: '#a9d3f5', b: '#6fb1e8' },
        { n: 'Menta', c: '#b8e6cf', b: '#6cc49a' },
        { n: 'Lila', c: '#d6c8f5', b: '#9f86e0' },
        { n: 'Rosa', c: '#f8c4d4', b: '#e48aa8' },
        { n: 'Durazno', c: '#fbd3b5', b: '#ec9a62' },
        { n: 'Dorado', c: '#f6cf7e', b: '#d9a23c' },
        { n: 'Salvia', c: '#cfe0c0', b: '#94b57a' },
        { n: 'Gris', c: '#dcdfe6', b: '#a2a9b8' }
    ];
    var BORDE_FIJO = '#2f3a52';

    var CSS_MENU = '.cg-menu{position:absolute;z-index:30;min-width:210px;max-width:280px;background:#fff;border:1px solid #e6e9f2;'
        + 'border-radius:12px;box-shadow:0 12px 32px rgba(20,30,60,.18);padding:6px;font-size:12.5px;line-height:1.35;color:#2a2f3d;user-select:none}'
        + '.cg-menu-t{font-weight:800;padding:6px 9px 7px;border-bottom:1px solid #eef1f6;margin-bottom:4px;overflow:hidden;text-overflow:ellipsis;white-space:nowrap}'
        + '.cg-menu-i{display:flex;align-items:center;gap:8px;width:100%;border:0;background:transparent;text-align:left;padding:7px 9px;'
        + 'border-radius:8px;cursor:pointer;font:inherit;color:inherit}'
        + '.cg-menu-i:hover{background:#f1f5fc}'
        + '.cg-menu-ic{width:18px;text-align:center;opacity:.8}'
        + '.cg-menu-s{font-size:10.5px;font-weight:800;letter-spacing:.05em;text-transform:uppercase;color:#8a93ad;padding:8px 9px 4px}'
        + '.cg-menu-col{display:flex;flex-wrap:wrap;gap:6px;padding:2px 9px 6px}'
        + '.cg-sw{width:22px;height:22px;border-radius:50%;cursor:pointer;border:2px solid #fff;box-shadow:0 0 0 1px #d9dee8}'
        + '.cg-sw:hover{transform:scale(1.12)}.cg-sw.on{box-shadow:0 0 0 2px #2f3a52}';

    function cargarEcharts() {
        if (window.echarts) { return Promise.resolve(); }
        if (cargando) { return cargando; }
        cargando = new Promise(function (ok, fallo) {
            var s = document.createElement('script');
            s.src = 'lib/echarts/echarts.min.js';
            s.onload = function () { ok(); };
            s.onerror = function () { cargando = null; fallo(new Error('No se pudo cargar ECharts')); };
            document.head.appendChild(s);
        });
        return cargando;
    }

    function colorPrimario() {
        var v = getComputedStyle(document.documentElement).getPropertyValue('--primary').trim();
        return v || '#2563eb';
    }

    // Esfera: brillo arriba a la izquierda que se funde en el color de base.
    function esfera(color, brillo) {
        return {
            type: 'radial', x: 0.35, y: 0.3, r: 0.78,
            colorStops: [{ offset: 0, color: brillo || '#ffffff' }, { offset: 0.55, color: color }, { offset: 1, color: color }]
        };
    }

    function estiloEsfera(color, borde, extra) {
        return Object.assign({
            color: esfera(color), borderColor: borde, borderWidth: 1,
            shadowBlur: 7, shadowOffsetX: 1.5, shadowOffsetY: 3, shadowColor: 'rgba(40, 70, 120, 0.22)'
        }, extra || {});
    }

    function escapar(t) {
        return (t || '').replace(/[<>&]/g, function (c) { return { '<': '&lt;', '>': '&gt;', '&': '&amp;' }[c]; });
    }

    function emphasisNormal(primario) {
        return { focus: 'adjacency', scale: 1.2, itemStyle: { color: esfera(COLOR_RELACION), borderColor: BORDE_RELACION, shadowBlur: 14, shadowOffsetY: 6, shadowColor: 'rgba(40, 90, 160, 0.35)' },
                 lineStyle: { width: 2, color: BORDE_RELACION, opacity: 0.8 }, label: { show: true, fontWeight: 'bold', color: '#1f2433' } };
    }

    function render(id, data, dotnet, opts) {
        opts = opts || {};
        return cargarEcharts().then(function () {
            var el = document.getElementById(id);
            if (!el) { return false; }
            var chart = charts.get(id);
            if (chart && chart.getDom() !== el) { chart.dispose(); chart = null; }
            if (!chart) {
                chart = window.echarts.init(el, null, { renderer: 'canvas' });
                charts.set(id, chart);
                var ro = new ResizeObserver(function () { chart.resize(); });
                ro.observe(el);
                chart.__ro = ro;
                el.addEventListener('contextmenu', function (e) { e.preventDefault(); });
                if (getComputedStyle(el).position === 'static') { el.style.position = 'relative'; }
            }
            chart.__id = id;
            chart.__dotnet = dotnet;
            chart.__puedeColorear = !!opts.puedeColorear;
            chart.__colores = {};
            data.nodos.forEach(function (n) { if (n.color) { chart.__colores[n.id] = n.color; } });
            chart.__fijados = chart.__fijados || {};
            cerrarMenu(chart);
            var primario = colorPrimario();
            var foco = opts.foco || null;
            var muchos = data.nodos.length > 80;
            // Tamano relativo a la nota mas conectada: en cerebros muy enlazados casi todas
            // tienen muchas conexiones y un tamano absoluto las volveria todas gigantes.
            var maxGrado = Math.max.apply(null, data.nodos.map(function (n) { return n.grado; }).concat([1]));
            var nodos = data.nodos.map(function (n) {
                var tam = 9 + 21 * Math.sqrt(n.grado / maxGrado);
                var esFoco = n.id === foco;
                return {
                    id: n.id,
                    name: n.titulo,
                    value: n.grado,
                    fantasma: n.fantasma,
                    symbolSize: esFoco ? tam + 6 : tam,
                    grupo: n.grupo,
                    itemStyle: n.fantasma
                        ? estiloEsfera(COLOR_FANTASMA, BORDE_FANTASMA, { shadowBlur: 3, shadowColor: 'rgba(0,0,0,0.08)' })
                        : estiloEsfera(COLOR_NOTA, esFoco ? '#2b6cb0' : BORDE_NOTA, esFoco ? { borderWidth: 3 } : null),
                    label: { show: !muchos || n.grado >= maxGrado * 0.35 || esFoco }
                };
            });
            var aristas = data.aristas.map(function (a) { return { source: a.origen, target: a.destino }; });
            chart.setOption({
                tooltip: {
                    formatter: function (p) {
                        if (p.dataType !== 'node') { return ''; }
                        var d = p.data;
                        var marca = d.__marca === 'coincide' ? '<br/><b style="color:' + BORDE_COINCIDE + '">Contiene la busqueda</b>'
                            : d.__marca === 'relacion' ? '<br/><b style="color:' + BORDE_RELACION + '">Conectada con una coincidencia</b>' : '';
                        return '<b>' + escapar(d.name) + '</b>' + (d.grupo ? '<br/><span style="color:#8a93ad">' + escapar(d.grupo) + '</span>' : '')
                            + '<br/>' + d.value + ' conexion(es)' + (d.fantasma ? '<br/><i>Nota aun no creada</i>' : '') + marca;
                    }
                },
                animationDurationUpdate: 450,
                series: [{
                    type: 'graph',
                    layout: 'force',
                    roam: true,
                    draggable: true,
                    cursor: 'pointer',
                    nodeScaleRatio: 0.35,
                    scaleLimit: { min: 0.15, max: 8 },
                    data: nodos,
                    links: aristas,
                    force: {
                        repulsion: muchos ? 120 : 180,
                        edgeLength: muchos ? [40, 110] : [60, 140],
                        gravity: muchos ? 0.1 : 0.08,
                        friction: 0.25,
                        layoutAnimation: true
                    },
                    label: { position: 'right', fontSize: 11, color: '#5c6378' },
                    lineStyle: { color: COLOR_LINEA, width: 1, opacity: muchos ? 0.45 : 0.85, curveness: 0.05 },
                    emphasis: emphasisNormal(primario),
                    blur: { itemStyle: { opacity: 0.12 }, lineStyle: { opacity: 0.04 }, label: { show: false } }
                }]
            }, true);
            chart.__base = nodos;
            chart.__aristas = aristas;
            // Colores elegidos para las notas (vienen del servidor).
            if (Object.keys(chart.__colores).length) {
                chart.setOption({ series: [{ data: nodos.map(function (n) { return personal(chart, Object.assign({}, n)); }) }] });
            }
            chart.__ids = nodos.map(function (n) { return n.id; });
            chart.__primario = primario;
            chart.__marcado = -1;
            chart.__filtro = null;
            chart.off('click');
            chart.on('click', function (p) {
                if (p.dataType !== 'node' || !dotnet) { return; }
                // Con filtro activo, las notas apagadas no responden.
                if (chart.__filtro && !chart.__filtro.visibles.has(p.data.id)) { return; }
                dotnet.invokeMethodAsync('AbrirNodoGrafo', p.data.id, !!p.data.fantasma);
            });
            // Clic en el fondo: quita el resaltado de un nodo enfocado.
            // OJO: off('click') sin handler quitaria tambien el de ECharts (el clic de los nodos).
            if (chart.__clicFondo) { chart.getZr().off('click', chart.__clicFondo); }
            chart.__clicFondo = function (e) { if (!e.target) { desmarcar(chart); } };
            chart.getZr().on('click', chart.__clicFondo);
            chart.off('contextmenu');
            chart.on('contextmenu', function (p) {
                if (p.event && p.event.event) { p.event.event.preventDefault(); }
                if (p.dataType !== 'node') { return; }
                if (chart.__filtro && !chart.__filtro.visibles.has(p.data.id)) { return; }
                mostrarMenu(chart, p.data, p.event.offsetX, p.event.offsetY);
            });
            if (chart.__cerrarMenu) { chart.getZr().off('mousedown', chart.__cerrarMenu); chart.getZr().off('mousewheel', chart.__cerrarMenu); }
            chart.__cerrarMenu = function () { cerrarMenu(chart); };
            chart.getZr().on('mousedown', chart.__cerrarMenu);
            chart.getZr().on('mousewheel', chart.__cerrarMenu);
            return true;
        });
    }

    // Copia de los nodos base con la posicion actual de cada uno (para que al cambiar el
    // estilo -filtro- la fisica siga desde donde estaban y no se rearme el grafo).
    function conPosicion(chart) {
        var data = chart.getModel().getSeriesByIndex(0).getData();
        return chart.__base.map(function (n, i) {
            var c = Object.assign({}, n);
            var l = data.getItemLayout(i);
            if (l && !isNaN(l[0]) && !isNaN(l[1])) { c.x = l[0]; c.y = l[1]; }
            return personal(chart, c);
        });
    }

    // Aplica lo que eligio el usuario sobre la nota: color propio y "fijada" (quieta).
    function personal(chart, c) {
        var col = chart.__colores[c.id];
        if (col && !c.fantasma) {
            var p = paletaDe(col);
            c.itemStyle = estiloEsfera(p.c, p.b);
        }
        if (chart.__fijados[c.id]) {
            c.fixed = true;
            c.itemStyle = Object.assign({}, c.itemStyle || {}, { borderColor: BORDE_FIJO, borderWidth: 2.5 });
        } else {
            c.fixed = false;
        }
        return c;
    }

    // Color de la paleta (o uno libre: borde algo mas oscuro con transparencia).
    function paletaDe(col) {
        var p = COLORES_NOTA.filter(function (x) { return x.c === col; })[0];
        return p || { c: col, b: col };
    }

    function guardarColor(chart, nodoId, color) {
        if (chart.__dotnet) { chart.__dotnet.invokeMethodAsync('ColorNotaGrafo', nodoId, color); }
    }

    // Vuelve a pintar los nodos sin mover el encuadre (respeta el filtro activo).
    function refrescar(chart) {
        if (chart.__filtro) {
            filtrar(chart.__id, Array.from(chart.__filtro.coinciden), true, chart.__filtro.conservarColor);
        } else {
            chart.setOption({ series: [{ data: conPosicion(chart) }] });
        }
    }

    function estilosMenu() {
        if (document.getElementById('cg-menu-css')) { return; }
        var st = document.createElement('style');
        st.id = 'cg-menu-css';
        st.textContent = CSS_MENU;
        document.head.appendChild(st);
    }

    function cerrarMenu(chart) {
        if (chart.__menu) { chart.__menu.remove(); chart.__menu = null; }
        if (chart.__menuEsc) { document.removeEventListener('keydown', chart.__menuEsc); chart.__menuEsc = null; }
    }

    function mostrarMenu(chart, nodo, x, y) {
        cerrarMenu(chart);
        estilosMenu();
        var el = chart.getDom();
        var fijado = !!chart.__fijados[nodo.id];
        var colorActual = chart.__colores[nodo.id] || null;
        var m = document.createElement('div');
        m.className = 'cg-menu';
        var html = '<div class="cg-menu-t" title="' + escapar(nodo.name) + '">' + escapar(nodo.name) + '</div>';
        if (!nodo.fantasma) {
            html += '<button type="button" class="cg-menu-i" data-a="abrir"><span class="cg-menu-ic">&#128196;</span>Abrir nota</button>';
        }
        html += '<button type="button" class="cg-menu-i" data-a="rel"><span class="cg-menu-ic">&#128279;</span>Ver relacionadas (' + nodo.value + ')</button>'
            + '<button type="button" class="cg-menu-i" data-a="fijar"><span class="cg-menu-ic">&#128204;</span>'
            + (fijado ? 'Soltar (vuelve a flotar)' : 'Fijar aqui (se queda quieta)') + '</button>';
        if (!nodo.fantasma && chart.__puedeColorear) {
            html += '<div class="cg-menu-s">Color</div><div class="cg-menu-col">';
            COLORES_NOTA.forEach(function (p) {
                html += '<span class="cg-sw' + (colorActual === p.c ? ' on' : '') + '" data-c="' + p.c + '" title="' + p.n + '" style="background:' + p.c + '"></span>';
            });
            html += '</div>';
            if (colorActual) { html += '<button type="button" class="cg-menu-i" data-a="sincolor"><span class="cg-menu-ic">&#10005;</span>Quitar color</button>'; }
        }
        m.innerHTML = html;
        el.appendChild(m);
        // Que no se salga del lienzo.
        var w = m.offsetWidth, h = m.offsetHeight;
        m.style.left = Math.max(6, Math.min(x + 6, el.clientWidth - w - 6)) + 'px';
        m.style.top = Math.max(6, Math.min(y + 6, el.clientHeight - h - 6)) + 'px';
        m.addEventListener('mousedown', function (e) { e.stopPropagation(); });
        m.addEventListener('wheel', function (e) { e.stopPropagation(); });
        m.addEventListener('contextmenu', function (e) { e.preventDefault(); e.stopPropagation(); });
        m.addEventListener('click', function (e) {
            var t = e.target.closest('[data-a],[data-c]');
            if (!t) { return; }
            var a = t.getAttribute('data-a');
            var c = t.getAttribute('data-c');
            cerrarMenu(chart);
            if (a === 'abrir' && chart.__dotnet) {
                chart.__dotnet.invokeMethodAsync('AbrirNodoGrafo', nodo.id, !!nodo.fantasma);
            } else if (a === 'rel') {
                var r = filtrar(chart.__id, [nodo.id]);
                if (chart.__dotnet) { chart.__dotnet.invokeMethodAsync('RelacionadasGrafo', nodo.name, r.coinciden, r.relacionadas); }
            } else if (a === 'fijar') {
                if (fijado) { delete chart.__fijados[nodo.id]; } else { chart.__fijados[nodo.id] = true; }
                refrescar(chart);
            } else if (a === 'sincolor') {
                delete chart.__colores[nodo.id];
                refrescar(chart);
                guardarColor(chart, nodo.id, null);
            } else if (c) {
                chart.__colores[nodo.id] = c;
                refrescar(chart);
                guardarColor(chart, nodo.id, c);
            }
        });
        chart.__menuEsc = function (e) { if (e.key === 'Escape') { cerrarMenu(chart); } };
        document.addEventListener('keydown', chart.__menuEsc);
        chart.__menu = m;
    }

    function cajaDe(nodos) {
        var xs = nodos.map(function (f) { return f.x; }), ys = nodos.map(function (f) { return f.y; });
        return [Math.min.apply(null, xs), Math.min.apply(null, ys), Math.max.apply(null, xs), Math.max.apply(null, ys)];
    }

    function desmarcar(chart) {
        if (chart.__marcado >= 0) {
            chart.dispatchAction({ type: 'downplay', seriesIndex: 0, dataIndex: chart.__marcado });
            chart.dispatchAction({ type: 'hideTip' });
            chart.__marcado = -1;
        }
    }

    // Modo busqueda. coinciden: ids de las notas que contienen el texto. Vacio = quitar filtro.
    // Devuelve { coinciden, relacionadas }.
    function filtrar(id, coinciden, sinZoom, conservarColor) {
        var chart = charts.get(id);
        if (!chart || !chart.__base) { return { coinciden: 0, relacionadas: 0 }; }
        desmarcar(chart);
        var fijos = conPosicion(chart), aristas = chart.__aristas;
        if (!coinciden || coinciden.length === 0) {
            chart.__filtro = null;
            // Sin filtro vuelve la fisica (desde donde estaban los nodos).
            chart.setOption({ series: [{ layout: 'force', data: fijos, links: aristas, emphasis: emphasisNormal(chart.__primario) }] });
            if (!sinZoom) { encuadrar(id); }
            return { coinciden: 0, relacionadas: 0 };
        }

        var m = new Set(coinciden.filter(function (x) { return chart.__ids.indexOf(x) >= 0; }));
        var r = new Set();
        aristas.forEach(function (a) {
            if (m.has(a.source) && !m.has(a.target)) { r.add(a.target); }
            if (m.has(a.target) && !m.has(a.source)) { r.add(a.source); }
        });
        var visibles = new Set(Array.from(m).concat(Array.from(r)));
        var muchasRel = r.size > 60;

        var datos = fijos.map(function (n) {
            var c = Object.assign({}, n);
            if (m.has(n.id)) {
                c.__marca = 'coincide';
                c.symbolSize = Math.max(n.symbolSize, 16) + 4;
                var pc = conservarColor && chart.__colores[n.id] ? paletaDe(chart.__colores[n.id]) : { c: COLOR_COINCIDE, b: BORDE_COINCIDE };
                c.itemStyle = estiloEsfera(pc.c, pc.b, { borderWidth: 2, opacity: 1, shadowBlur: 12, shadowOffsetY: 5, shadowColor: 'rgba(60, 60, 60, 0.3)' });
                c.label = { show: true, fontWeight: 'bold', color: '#2a2f3d' };
                c.z = 3;
            } else if (r.has(n.id)) {
                c.__marca = 'relacion';
                c.itemStyle = estiloEsfera(COLOR_RELACION, BORDE_RELACION, { opacity: 1 });
                c.label = { show: !muchasRel, color: '#37415c' };
                c.z = 2;
            } else {
                c.__marca = null;
                c.symbolSize = Math.max(6, n.symbolSize * 0.7);
                c.itemStyle = { color: COLOR_APAGADO, borderColor: COLOR_APAGADO, opacity: 0.35, shadowBlur: 0 };
                c.label = { show: false };
                c.emphasis = { disabled: true };
                c.tooltip = { show: false };
                c.cursor = 'default';
                c.z = 1;
            }
            return c;
        });
        var enlaces = aristas.map(function (a) {
            var e = { source: a.source, target: a.target };
            if (m.has(a.source) || m.has(a.target)) {
                e.lineStyle = { color: BORDE_COINCIDE, opacity: 0.45, width: 1.2 };
            } else if (visibles.has(a.source) && visibles.has(a.target)) {
                e.lineStyle = { color: BORDE_RELACION, opacity: 0.15, width: 1 };
            } else {
                e.lineStyle = { opacity: 0.025 };
                e.emphasis = { disabled: true };
            }
            return e;
        });
        // Las notas fijadas conservan su borde oscuro tambien con filtro.
        datos.forEach(function (c) {
            if (chart.__fijados[c.id] && c.__marca) { c.itemStyle = Object.assign({}, c.itemStyle, { borderColor: BORDE_FIJO, borderWidth: 2.5 }); }
        });
        chart.__filtro = { coinciden: m, visibles: visibles, conservarColor: !!conservarColor };
        chart.setOption({
            series: [{
                // Con filtro los nodos se quedan quietos donde estan: asi se navega sin que salten.
                layout: 'none',
                data: datos,
                links: enlaces,
                // Pasar el puntero solo agranda la nota: no cambia lo resaltado por la busqueda.
                emphasis: { focus: 'none', scale: 1.25, label: { show: true, fontWeight: 'bold' } }
            }]
        });

        // Encuadra lo que quedo visible.
        var vis = datos.filter(function (d) { return visibles.has(d.id); });
        if (!sinZoom && vis.length && vis[0].x !== undefined) {
            var caja = cajaDe(vis), total = cajaDe(datos);
            var ancho = Math.max(caja[2] - caja[0], 1), alto = Math.max(caja[3] - caja[1], 1);
            var zoom = Math.min((total[2] - total[0]) / ancho, (total[3] - total[1]) / alto) * 0.85;
            zoom = Math.max(1, Math.min(zoom, 4));
            chart.setOption({ series: [{ center: [(caja[0] + caja[2]) / 2, (caja[1] + caja[3]) / 2], zoom: zoom }] });
        }
        return { coinciden: m.size, relacionadas: r.size };
    }

    // Centra, acerca y resalta el nodo indicado. Devuelve false si no esta.
    function enfocar(id, nodoId) {
        var chart = charts.get(id);
        if (!chart || !chart.__ids) { return false; }
        var idx = chart.__ids.indexOf(nodoId);
        if (idx < 0) { return false; }
        desmarcar(chart);
        try {
            var l = chart.getModel().getSeriesByIndex(0).getData().getItemLayout(idx);
            var zoomActual = chart.getOption().series[0].zoom || 1;
            if (l) { chart.setOption({ series: [{ center: [l[0], l[1]], zoom: Math.max(zoomActual, 2.2) }] }); }
        } catch (e) { }
        chart.dispatchAction({ type: 'highlight', seriesIndex: 0, dataIndex: idx });
        chart.dispatchAction({ type: 'showTip', seriesIndex: 0, dataIndex: idx });
        chart.__marcado = idx;
        return true;
    }

    // Vuelve a la vista completa (sin quitar el filtro).
    function encuadrar(id) {
        var chart = charts.get(id);
        if (!chart) { return; }
        desmarcar(chart);
        var actuales = conPosicion(chart).filter(function (n) { return n.x !== undefined; });
        if (!actuales.length) { return; }
        var caja = cajaDe(actuales);
        chart.setOption({ series: [{ center: [(caja[0] + caja[2]) / 2, (caja[1] + caja[3]) / 2], zoom: 1 }] });
    }

    // Vacia una caja de texto (el servidor no la reescribe para no pisar lo que se teclea).
    function vaciar(el) { if (el) { el.value = ''; } }

    function liberar(id) {
        var chart = charts.get(id);
        if (!chart) { return; }
        cerrarMenu(chart);
        if (chart.__ro) { chart.__ro.disconnect(); }
        chart.dispose();
        charts.delete(id);
    }

    // Lleva al final una lista con scroll (p. ej. los mensajes del chat de un agente).
    function bajar(id) {
        var e = document.getElementById(id);
        if (e) { e.scrollTop = e.scrollHeight; }
    }

    window.cerebroGrafo = { render: render, liberar: liberar, bajar: bajar, enfocar: enfocar, encuadrar: encuadrar, filtrar: filtrar, vaciar: vaciar };
})();
