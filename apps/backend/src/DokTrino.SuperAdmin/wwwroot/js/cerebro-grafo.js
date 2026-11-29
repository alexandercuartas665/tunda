// Grafo de notas de un cerebro (vista tipo Obsidian) con Apache ECharts.
// ECharts (~1 MB) se carga bajo demanda la primera vez que se abre un grafo.
// Nodos = notas (los "fantasma" son enlaces a notas que aun no existen); aristas = [[enlaces]].
// Clic en un nodo -> dotnet.invokeMethodAsync('AbrirNodoGrafo', id, fantasma).
// Fisica de fuerzas animada estilo Obsidian: los nodos flotan hasta acomodarse y se pueden
// arrastrar (los vecinos los siguen). Las notas se dibujan como esferas con sombra.
// filtrar() deja el grafo en modo busqueda: coincidencias en un color, sus vecinas en otro y el
// resto atras, apagado y sin reaccionar al puntero; mientras hay filtro los nodos quedan quietos.
// enfocar() centra un nodo.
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
            }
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
            return c;
        });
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
    function filtrar(id, coinciden) {
        var chart = charts.get(id);
        if (!chart || !chart.__base) { return { coinciden: 0, relacionadas: 0 }; }
        desmarcar(chart);
        var fijos = conPosicion(chart), aristas = chart.__aristas;
        if (!coinciden || coinciden.length === 0) {
            chart.__filtro = null;
            // Sin filtro vuelve la fisica (desde donde estaban los nodos).
            chart.setOption({ series: [{ layout: 'force', data: fijos, links: aristas, emphasis: emphasisNormal(chart.__primario) }] });
            encuadrar(id);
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
                c.itemStyle = estiloEsfera(COLOR_COINCIDE, BORDE_COINCIDE, { borderWidth: 2, opacity: 1, shadowBlur: 12, shadowOffsetY: 5, shadowColor: 'rgba(150, 100, 20, 0.35)' });
                c.label = { show: true, fontWeight: 'bold', color: '#4a3a12' };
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
        chart.__filtro = { coinciden: m, visibles: visibles };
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
        if (vis.length && vis[0].x !== undefined) {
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
