// Skrivebeskyttet kart for én rapport. Brukes på bekreftelsessiden etter innsending
// og på rapportdetaljer. Hvert element med data-report-map="<GeoJSON>" får et kart
// som viser hinderet som punkt (markør) eller linje (rød linje med punktene markert).
(function () {
    'use strict';

    var TILE_URL = 'https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png';
    var ATTRIBUTION = '&copy; OpenStreetMap contributors';
    var NORWAY_CENTER = [59.91, 10.75];
    var LINE_STYLE = { color: 'red', weight: 4, opacity: 1, lineCap: 'butt' };
    var VERTEX_STYLE = { radius: 4, color: '#000', weight: 2, fillColor: 'red', fillOpacity: 1 };

    // Lokasjonen lagres som GeoJSON-tekst; eldre rapporter kan være dobbelt-serialisert.
    function parseLocation(raw) {
        try {
            var geo = JSON.parse(raw);
            if (typeof geo === 'string') {
                geo = JSON.parse(geo);
            }
            return geo;
        } catch (e) {
            return null;
        }
    }

    function toLatLng(coordinate) {
        return [coordinate[1], coordinate[0]];
    }

    function renderLine(map, coordinates) {
        var latlngs = coordinates.map(toLatLng);
        var line = L.polyline(latlngs, LINE_STYLE).addTo(map);

        // Marker hvert punkt piloten satte, samme stil som i registreringsskjemaet.
        latlngs.forEach(function (latlng) {
            L.circleMarker(latlng, VERTEX_STYLE).addTo(map).bringToFront();
        });

        map.fitBounds(line.getBounds(), { padding: [20, 20] });
    }

    function render(element) {
        var map = L.map(element);
        L.tileLayer(TILE_URL, { attribution: ATTRIBUTION }).addTo(map);
        map.setView(NORWAY_CENTER, 5);

        var geo = parseLocation(element.getAttribute('data-report-map'));
        if (!geo || !Array.isArray(geo.coordinates) || geo.coordinates.length === 0) {
            console.warn('Report location could not be read; showing all of Norway.');
            return;
        }

        if (geo.type === 'Point') {
            var latlng = toLatLng(geo.coordinates);
            map.setView(latlng, 13);
            L.marker(latlng).addTo(map);
        } else if (geo.type === 'LineString') {
            renderLine(map, geo.coordinates);
        }
    }

    document.querySelectorAll('[data-report-map]').forEach(render);
})();
