// Skjema for registrering av hinder (Obstacle/DataForm).
// Kartet lar piloten plassere et punkt eller tegne en linje; posisjonen lagres som GeoJSON
// i det skjulte feltet ObstacleLocation. Registerførere får kartet i skrivebeskyttet modus
// (data-read-only på #mapWrapper). Ved redigering av utkast gjenopprettes lagret posisjon.
(function () {
    // Lagret posisjon fra serveren (utkast), lest før kartlogikken kan endre feltet.
    var initialLocationInput = document.getElementById('ObstacleLocation');
    var initialLocation = initialLocationInput ? initialLocationInput.value : '';

        /* Configure jQuery Validate to include hidden inputs (like ObstacleLocation) in validation */
        if (window.jQuery && jQuery.validator) {
            jQuery(function(){
                var $form = jQuery('form[method="post"][action$="DataForm"], form').first();
                var v = $form.data('validator');
                if (v && v.settings) { v.settings.ignore = ""; }
                else { jQuery.validator.setDefaults({ ignore: [] }); }
            });
        }

        /* Obstacle type button selector functionality */
        (function () {
            var buttons = Array.prototype.slice.call(document.querySelectorAll('[data-obstacle-type]'));
            var hiddenType = document.getElementById('ObstacleType');

            if (!buttons.length || !hiddenType) {
                return;
            }

            function select(value) {
                buttons.forEach(function (btn) {
                    var isSelected = btn.getAttribute('data-obstacle-type') === value;
                    btn.classList.toggle('obstacle-type-selected', isSelected);
                    btn.setAttribute('aria-pressed', isSelected ? 'true' : 'false');
                });
                hiddenType.value = value;
            }

            buttons.forEach(function (btn) {
                btn.addEventListener('click', function () {
                    var value = btn.getAttribute('data-obstacle-type');
                    select(value);
                });
            });

            if (hiddenType.value) {
                select(hiddenType.value);
            }
        })();
        /* End obstacle type selector */

        /* Obstacle type information panel toggle */
        (function () {
            var toggle = document.getElementById('ObstacleTypeInfoToggle');
            var panel = document.getElementById('ObstacleTypeInfoPanel');

            if (!toggle || !panel) {
                return;
            }

            function showPanel() {
                panel.classList.remove('hidden');
                toggle.setAttribute('aria-expanded', 'true');
            }

            function hidePanel() {
                if (!panel.classList.contains('hidden')) {
                    panel.classList.add('hidden');
                    toggle.setAttribute('aria-expanded', 'false');
                }
            }

            toggle.addEventListener('click', function (e) {
                e.preventDefault();
                e.stopPropagation();
                if (panel.classList.contains('hidden')) {
                    showPanel();
                } else {
                    hidePanel();
                }
            });

            panel.addEventListener('click', function (e) {
                e.stopPropagation();
            });

            document.addEventListener('click', function () {
                hidePanel();
            });

            document.addEventListener('keydown', function (e) {
                if (e.key === 'Escape') {
                    hidePanel();
                }
            });
        })();
        // ----- End obstacle type info toggle -----

        // Starter kartet og sentrerer først på Kvadraturen i Kristiansand
        const map = L.map('map').setView([58.1467, 7.9956], 15);
        L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
            attribution: '&copy; OpenStreetMap contributors',
            maxZoom: 16
        }).addTo(map);

        map.locate({ setView: true, maxZoom: 15 });

        map.on('locationfound', function (e) {
            L.circleMarker(e.latlng, {
                radius: 8,
                fillColor: '#007bff',
                color: '#ffffff',
                weight: 2,
                opacity: 1,
                fillOpacity: 1
            }).addTo(map);
        });

        map.on('locationerror', function () {
            alert('Could not retrieve your location.');
        });

        /* References to map markers, hidden inputs, and UI elements */
        var marker = null;
        var hidden = document.getElementById('ObstacleLocation');
        var hint = document.getElementById('coordsHint');
        /* Layer group for displaying saved/approved obstacles from database */
        var savedObstaclesLayer = L.layerGroup().addTo(map);
        var formSection = document.getElementById('formSection');
        var mapWrapper = document.getElementById('mapWrapper');
        var appBody = document.body;
        var toggleMapButton = document.getElementById('toggleMapButton');
        var minimizeIcon = document.getElementById('minimizeIcon');
        var maximizeIcon = document.getElementById('maximizeIcon');

        /* Determine if user is in read-only mode (registrar) */
        var isReadOnly = !!mapWrapper && mapWrapper.getAttribute('data-read-only') === 'true';

        /* Initialize fullscreen state for pilots */
        if (!isReadOnly && appBody && mapWrapper && mapWrapper.classList.contains('map-fullscreen')) {
            appBody.classList.add('map-lock');
        }

        /* Dynamic scaling of markers and lines based on map zoom level */
        function getScaleForZoom(zoom) {
            var baseZoom = 15;
            var scale = Math.pow(1.3, zoom - baseZoom);
            return Math.max(0.3, Math.min(scale, 3));
        }

        function updateAllScales() {
            var zoom = map.getZoom();
            var scale = getScaleForZoom(zoom);

            // Oppdater lagrede hinder
            savedObstaclesLayer.eachLayer(function(layer) {
                if (layer instanceof L.CircleMarker) {
                    layer.setRadius(8 * scale);
                } else if (layer instanceof L.Polyline) {
                    layer.setStyle({ weight: 4 * scale });
                }
            });

            // Oppdater aktiv linje
            if (polyline) {
                polyline.setStyle({ weight: 4 * scale });
            }
            if (startCircle) startCircle.setRadius(4 * scale);
            if (endCircle) endCircle.setRadius(4 * scale);
        }

        map.on('zoomend', updateAllScales);

        /* Drawing mode state: 'point' for single point obstacles, 'line' for LineString obstacles */
        var drawMode = 'point'; // 'point' eller 'line'
        var modePoint = document.getElementById('modePoint');
        var modeLine = document.getElementById('modeLine');
        var clearBtn = document.getElementById('clearDrawBtn');
        var linePoints = []; // [ [lat, lng], ... ] - Array som holder koordinater for linjen
        var polyline = null; // Leaflet polyline for visning av linjen på kartet
        var startCircle = null; // Sirkel ved starten av linjen
        var endCircle = null;   /* Circle marker at end of line */
        var lineLocked = false; /* Prevents adding more points after line is locked (Done clicked) */

        /* Save Point location as GeoJSON in hidden input */
        function setLocation(lat, lng) {
            var payload = {
                type: "Point",
                coordinates: [Number(lng.toFixed(6)), Number(lat.toFixed(6))]
            };
            hidden.value = JSON.stringify(payload);
            if (hint) {
                hint.textContent = "Selected: lat " + lat.toFixed(6) + ", lng " + lng.toFixed(6);
            }

            /* Show form section when location is selected */
            if (formSection && formSection.style.display === 'none') {
                formSection.style.display = 'block';
                /* Don't auto-scroll if map is fullscreen */
                if (!mapWrapper || !mapWrapper.classList.contains('map-fullscreen')) {
                    formSection.scrollIntoView({ behavior: 'smooth', block: 'start' });
                }
            }

            /* Exit fullscreen automatically after location is marked */
            if (mapWrapper && mapWrapper.classList.contains('map-fullscreen')) {
                toggleFullscreenMap();
                /* Scroll to form after exiting fullscreen */
                setTimeout(function() {
                    if (formSection) {
                        formSection.scrollIntoView({ behavior: 'smooth', block: 'start' });
                    }
                }, 350); // Wait for transition to complete (300ms + small buffer)
            }
        }

        /* Save LineString location as GeoJSON in hidden input */
        function setLocationLine(points) { // points: [ [lat, lng], ... ]
            if (!points || points.length < 2) { hidden.value = ''; return; }
            // Konverter fra [lat, lng] til [lng, lat] for GeoJSON-format
            var coords = points.map(function (p) { return [Number(p[1].toFixed(6)), Number(p[0].toFixed(6))]; });
            var payload = { type: "LineString", coordinates: coords };
            hidden.value = JSON.stringify(payload);
            if (hint) { hint.textContent = 'Line with ' + points.length + ' points.'; }

            // Vis skjemaet for å registrere hinder når brukeren har valgt en posisjon på kartet.
            if (formSection && formSection.style.display === 'none') {
                formSection.style.display = 'block';
                // Don't scroll into view if map is fullscreen - let user decide when to minimize
                if (!mapWrapper || !mapWrapper.classList.contains('map-fullscreen')) {
                    formSection.scrollIntoView({ behavior: 'smooth', block: 'start' });
                }
                // REMOVED: hidePilotMenu();
            }

            /* Exit fullscreen automatically after location is marked */
            if (mapWrapper && mapWrapper.classList.contains('map-fullscreen')) {
                toggleFullscreenMap();
                /* Scroll to form after exiting fullscreen */
                setTimeout(function() {
                    if (formSection) {
                        formSection.scrollIntoView({ behavior: 'smooth', block: 'start' });
                    }
                }, 350); // Wait for transition to complete (300ms + small buffer)
            }
        }

        // Plasserer eller flytter markør på kartet
        function placeOrMoveMarker(latlng) {
            if (!marker) {
                marker = L.marker(latlng, { draggable: true }).addTo(map);
                marker.on('dragend', function (e) {
                    var p = e.target.getLatLng();
                    setLocation(p.lat, p.lng);
                });
            } else {
                marker.setLatLng(latlng);
            }
            setLocation(latlng.lat, latlng.lng);
        }

        /* Display warning popup on map for user feedback */
        function showLocationWarningPopup(latlng, message) {
            // Fjern eksisterende popup hvis den finnes
            if (map._locationWarningPopup) {
                map.removeLayer(map._locationWarningPopup);
            }

            // Opprett en midlertidig markør for popup
            var tempMarker = L.marker(latlng, {
                icon: L.divIcon({
                    className: 'location-warning-marker',
                    html: '',
                    iconSize: [0, 0]
                })
            }).addTo(map);

            // Bind popup til markøren
            tempMarker.bindPopup(message, {
                closeButton: true,
                autoClose: true,
                autoPan: true,
                className: 'location-warning-popup'
            }).openPopup();

            // Lagre referanse for senere opprydding
            map._locationWarningPopup = tempMarker;

            // Fjern popup automatisk etter 5 sekunder
            setTimeout(function() {
                if (map._locationWarningPopup) {
                    map.removeLayer(map._locationWarningPopup);
                    map._locationWarningPopup = null;
                }
            }, 5000);
        }

        /* Map click handler: place marker (point mode) or add point to line (line mode) */
        if (!isReadOnly) {
            map.on('click', function (e) {
                // Velg: punkt eller bygg linje
                if (typeof drawMode === 'string' && drawMode === 'line') {
                    if (lineLocked) {
                        /* Show warning if line is already locked */
                        showLocationWarningPopup(
                            e.latlng,
                            '<div style="text-align: center; padding: 5px;"><strong>The line is already saved!</strong><br>Click "Clear" to start over.</div>'
                        );
                        return;
                    }

                    /* No confirmation needed - it's natural to add more points to a line */
                    /* User can always click "Clear" if they want to start over */

                    var zoom = map.getZoom();
                    var scale = getScaleForZoom(zoom);

                    /* Add new point to line */
                    linePoints.push([e.latlng.lat, e.latlng.lng]);

                    /* Create or update polyline visualization */
                    if (!polyline) { 
                        polyline = L.polyline(linePoints, { color: 'red', weight: 4 * scale, lineCap: 'butt' }).addTo(map); 
                    } else { 
                        polyline.setLatLngs(linePoints); 
                    }

                    /* Update start and end circle markers */
                    if (startCircle) { map.removeLayer(startCircle); startCircle = null; }
                    if (endCircle) { map.removeLayer(endCircle); endCircle = null; }

                    if (linePoints.length > 0) {
                        startCircle = L.circleMarker(linePoints[0], { 
                            radius: 4 * scale, 
                            color: '#000', 
                            weight: 2, 
                            fillColor: 'red', 
                            fillOpacity: 1 
                        }).addTo(map);
                    }

                    if (linePoints.length > 1) {
                        endCircle = L.circleMarker(linePoints[linePoints.length - 1], { 
                            radius: 4 * scale, 
                            color: '#000', 
                            weight: 2, 
                            fillColor: 'red', 
                            fillOpacity: 1 
                        }).addTo(map);
                    }

                    /* Update hint text based on line state */
                    if (linePoints.length >= 2) { 
                        if (hint) hint.textContent = 'Line points: ' + linePoints.length + '. Press Done to save.'; 
                    } else { 
                        hidden.value = ''; 
                        if (hint) hint.textContent = 'Add at least 2 points for a line.'; 
                    }
                } else {
                    /* Point mode - check if marker already exists and confirm move */
                    if (marker) {
                        /* Show confirmation before moving existing marker */
                        if (!confirm('You have already marked a location. Do you want to move the marker to this new position?')) {
                            return;
                        }
                    }
                    /* Place or move marker to clicked location */
                    placeOrMoveMarker(e.latlng);
                }
            });
        } else {
            /* For registrars: read-only mode - just display coordinates on click */
            map.on('click', function (e) {
                if (hint) {
                    hint.textContent = "Lat: " + e.latlng.lat.toFixed(6) + ", Lng: " + e.latlng.lng.toFixed(6) + " (View only)";
                }
            });
        }

        /* LocalStorage key for persisting obstacles (legacy - now loads from database) */
        const LS_KEY = 'persisted_obstacles_v1';

        /* Load obstacles from localStorage (legacy functionality) */
        function loadSavedObstacles() {
            try {
                var raw = localStorage.getItem(LS_KEY);
                return raw ? JSON.parse(raw) : [];
            } catch (_) { return []; }
        }

        /* Save obstacles to localStorage (legacy functionality) */
        function saveAll(obstacles) {
            try { localStorage.setItem(LS_KEY, JSON.stringify(obstacles)); } catch (_) { /* ignore */ }
        }

        /* Calculate line length using Haversine formula (returns meters) */
        function calculateLineLength(coordinates) {
            if (!coordinates || coordinates.length < 2) return 0;

            var totalLength = 0;
            for (var i = 0; i < coordinates.length - 1; i++) {
                var lat1 = coordinates[i][0];
                var lng1 = coordinates[i][1];
                var lat2 = coordinates[i + 1][0];
                var lng2 = coordinates[i + 1][1];

                /* Haversine formula to calculate distance between two points */
                var R = 6371000; // Jordens radius i meter
                var dLat = (lat2 - lat1) * Math.PI / 180;
                var dLng = (lng2 - lng1) * Math.PI / 180;
                var a = Math.sin(dLat / 2) * Math.sin(dLat / 2) +
                        Math.cos(lat1 * Math.PI / 180) * Math.cos(lat2 * Math.PI / 180) *
                        Math.sin(dLng / 2) * Math.sin(dLng / 2);
                var c = 2 * Math.atan2(Math.sqrt(a), Math.sqrt(1 - a));
                var distance = R * c;

                totalLength += distance;
            }

            return totalLength;
        }

        /* Helper: Format value with unit */
        function formatValue(val) {
            return (val !== null && val !== undefined && val !== '') ? (val + ' m') : 'Ikke spesifisert';
        }

        /* Leaflet renders popup and tooltip strings as HTML. Obstacle data comes from users,
           so every value is escaped before it is put into markup. */
        function escapeHtml(value) {
            return String(value == null ? '' : value)
                .replace(/&/g, '&amp;')
                .replace(/</g, '&lt;')
                .replace(/>/g, '&gt;')
                .replace(/"/g, '&quot;')
                .replace(/'/g, '&#39;');
        }

        /* Helper: Build popup HTML for obstacle markers */
        function buildPopupHtml(label, h, w, lengthText) {
            var html = '<div style="min-width:180px">' +
                '<div><strong>Type:</strong> ' + escapeHtml(label) + '</div>' +
                '<div><strong>Høyde:</strong> ' + escapeHtml(h) + '</div>';
            if (lengthText) html += '<div><strong>Lengde:</strong> ' + escapeHtml(lengthText) + '</div>';
            html += '<div><strong>Bredde:</strong> ' + escapeHtml(w) + '</div></div>';
            return html;
        }

        /* Helper: Build tooltip text for obstacle markers (escaped, since tooltips are HTML too) */
        function buildTooltip(label, h, w, lengthText) {
            var text = label + ' - H:' + h;
            if (lengthText) text += ' - L:' + lengthText;
            if (w !== 'Ikke spesifisert') text += ' - B:' + w;
            return escapeHtml(text);
        }

        /* Helper: Add endpoint circle marker for line obstacles */
        function addEndpointCircle(latlng, label) {
            L.circleMarker(latlng, {
                radius: 5, color: '#000', weight: 2, fillColor: '#dc2626', fillOpacity: 1
            }).bindTooltip(escapeHtml(label), { permanent: false }).addTo(savedObstaclesLayer);
        }

        /* Load approved obstacles from database via API endpoint */
        async function loadObstaclesFromDatabase() {
            try {
                const response = await fetch('/api/obstacles/approved');
                if (!response.ok) return [];
                const reports = await response.json();
                return reports.map(r => {
                    try {
                        const location = typeof r.location === 'string' ? JSON.parse(r.location) : r.location;
                        if (location.type === 'Point' && location.coordinates) {
                            return {
                                id: r.id,
                                type: r.type,
                                height: r.height,
                                lat: location.coordinates[1],
                                lng: location.coordinates[0]
                            };
                        } else if (location.type === 'LineString' && location.coordinates) {
                            return {
                                id: r.id,
                                type: r.type,
                                height: r.height,
                                geometry: location
                            };
                        }
                    } catch (e) {
                        console.warn('Failed to parse location for report', r.id, e);
                    }
                    return null;
                }).filter(o => o !== null);
            } catch (e) {
                console.error('Failed to load obstacles from database', e);
                return [];
            }
        }

        /* Render saved obstacles on map, loading from database instead of localStorage */
        async function renderSavedObstacles() {
            savedObstaclesLayer.clearLayers();
            var zoom = map.getZoom();
            var scale = getScaleForZoom(zoom);

            /* Load obstacles from database API */
            const obstacles = await loadObstaclesFromDatabase();

            obstacles.forEach(function (o) {
                if (!o) return;

                var label = o.type || 'Obstacle';
                var h = formatValue(o.height);
                var w = formatValue(null); /* Width not stored in database */

                /* Handle LineString obstacles */
                if (o.geometry && o.geometry.type === 'LineString' && o.geometry.coordinates) {
                    var latlngs = o.geometry.coordinates.map(function(c) { return [c[1], c[0]]; });
                    var lengthText = (function(len) {
                        return len >= 1000 ? (len / 1000).toFixed(2) + ' km' : len.toFixed(2) + ' m';
                    })(calculateLineLength(latlngs));

                    var polyline = L.polyline(latlngs, { color: '#dc2626', weight: 4 * scale, opacity: 0.8, lineCap: 'butt' });
                    polyline.bindPopup(buildPopupHtml(label, h, w, lengthText));
                    polyline.bindTooltip(buildTooltip(label, h, w, lengthText), { sticky: true });
                    polyline.addTo(savedObstaclesLayer);

                    // Add start/end markers
                    if (latlngs.length > 0) {
                        L.circleMarker(latlngs[0], { 
                            radius: 5 * scale, 
                            color: '#000', 
                            weight: 2, 
                            fillColor: '#dc2626', 
                            fillOpacity: 1 
                        }).bindTooltip('Start', { permanent: false }).addTo(savedObstaclesLayer);
                    }
                    if (latlngs.length > 1) {
                        L.circleMarker(latlngs[latlngs.length - 1], { 
                            radius: 5 * scale, 
                            color: '#000', 
                            weight: 2, 
                            fillColor: '#dc2626', 
                            fillOpacity: 1 
                        }).bindTooltip('Slutt', { permanent: false                         }).addTo(savedObstaclesLayer);
                    }
                }
                /* Handle Point obstacles */
                else if (typeof o.lat === 'number' && typeof o.lng === 'number') {
                    var cm = L.circleMarker([o.lat, o.lng], {
                        radius: 8 * scale, color: '#b91c1c', weight: 2, fillColor: '#dc2626', fillOpacity: 0.8
                    });
                    cm.bindPopup(buildPopupHtml(label, h, w));
                    cm.bindTooltip(buildTooltip(label, h, w), { sticky: true });
                    cm.addTo(savedObstaclesLayer);
                }
            });
        }

        /* Initial render of saved obstacles */
        renderSavedObstacles();

        /* Add locate control for user location detection */
        L.control.locate().addTo(map);

        /* Custom Leaflet control for drawing modes: Point / Line / Done / Clear */
        (function(){
            var ctrl = L.control({ position: 'topleft' });
            ctrl.onAdd = function(map){
                var container = L.DomUtil.create('div', 'leaflet-bar');

                /* Point mode button */
                var btnPoint = L.DomUtil.create('a', 'mode-btn', container);
                btnPoint.href = '#'; btnPoint.title = 'Point'; btnPoint.setAttribute('aria-label','Point');
                /* Use Leaflet's standard marker icon */
                btnPoint.innerHTML = '<img src="/lib/leaflet/dist/images/marker-icon.png" alt="Point">';

                /* Line mode button */
                var btnLine = L.DomUtil.create('a', 'mode-btn', container);
                btnLine.href = '#'; btnLine.title = 'Line'; btnLine.setAttribute('aria-label','Line');
                btnLine.innerHTML = '\n<svg viewBox="0 0 24 24" xmlns="http://www.w3.org/2000/svg">\n  <path d="M4 16 L20 8" stroke="red" stroke-width="3" stroke-linecap="butt" fill="none"/>\n  <circle cx="4" cy="16" r="3" fill="red" stroke="#111" stroke-width="2"/>\n  <circle cx="20" cy="8" r="3" fill="red" stroke="#111" stroke-width="2"/>\n</svg>\n';

                /* Done button - locks line when clicked */
                var btnDone = L.DomUtil.create('a', 'mode-btn', container);
                btnDone.href = '#'; btnDone.title = 'Done'; btnDone.setAttribute('aria-label','Done');
                btnDone.innerHTML = '\n<svg viewBox="0 0 24 24" xmlns="http://www.w3.org/2000/svg">\n  <path d="M5 13 L9 17 L19 7" stroke="#111" stroke-width="2" fill="none" stroke-linecap="round" stroke-linejoin="round"/>\n</svg>\n';

                /* Clear button - removes current marker/line */
                var btnClear = L.DomUtil.create('a', 'mode-btn', container);
                btnClear.href = '#'; btnClear.title = 'Clear'; btnClear.setAttribute('aria-label','Clear');
                btnClear.innerHTML = '\n<svg viewBox="0 0 24 24" xmlns="http://www.w3.org/2000/svg">\n  <path d="M6 6 L18 18 M18 6 L6 18" stroke="#111" stroke-width="2" stroke-linecap="round"/>\n</svg>\n';

                /* Update active button state */
                function updateActive(){
                    btnPoint.classList.toggle('active', drawMode === 'point');
                    btnLine.classList.toggle('active', drawMode === 'line');
                }

                /* Event handlers for control buttons */
                L.DomEvent.on(btnPoint, 'click', function(e){ 
                    L.DomEvent.preventDefault(e); 
                    setMode('point'); 
                    updateActive(); 
                });

                L.DomEvent.on(btnLine,  'click', function(e){ 
                    L.DomEvent.preventDefault(e); 
                    setMode('line');  
                    updateActive(); 
                });

                L.DomEvent.on(btnDone,  'click', function(e){
                    L.DomEvent.preventDefault(e);
                    if (drawMode === 'line') {
                        if (linePoints.length >= 2) {
                            setLocationLine(linePoints);
                            lineLocked = true;
                            if (hint) hint.textContent = 'Line saved. You can submit the form or click Clear to edit.';
                        } else {
                            if (hint) hint.textContent = 'Add at least 2 points to complete a line.';
                        }
                    } else {
                        if (hint) hint.textContent = 'Switch to Line mode to draw a line.';
                    }
                });

                L.DomEvent.on(btnClear, 'click', function(e){
                    L.DomEvent.preventDefault(e);
                    /* Clear both point marker and line */
                    if (marker) { map.removeLayer(marker); marker = null; }
                    if (polyline) { map.removeLayer(polyline); polyline = null; }
                    if (startCircle) { map.removeLayer(startCircle); startCircle = null; }
                    if (endCircle) { map.removeLayer(endCircle); endCircle = null; }
                    linePoints = [];
                    hidden.value = '';
                    if (hint) hint.textContent = (drawMode === 'line') ? 'Line mode: click to add points.' : 'Click on the map to place a marker.';
                    lineLocked = false;
                });

                /* Prevent clicks on control from bubbling to map */
                L.DomEvent.disableClickPropagation(container);
                L.DomEvent.disableScrollPropagation(container);

                updateActive();
                return container;
            };
            /* Drawing tools are only shown when the user can place obstacles */
            if (!isReadOnly) {
                ctrl.addTo(map);
            }
        })();

        /* Switch between point and line drawing modes */
        function setMode(mode) {
            drawMode = mode;
            if (mode === 'point') {
                /* Clear line when switching to point mode */
                linePoints = [];
                if (polyline) { map.removeLayer(polyline); polyline = null; }
                if (startCircle) { map.removeLayer(startCircle); startCircle = null; }
                if (endCircle) { map.removeLayer(endCircle); endCircle = null; }
                hidden.value = '';
                if (hint) hint.textContent = 'Click on the map to place a marker.';
                lineLocked = false;
            } else {
                /* Remove point marker when switching to line mode */
                if (marker) { map.removeLayer(marker); marker = null; }
                hidden.value = '';
                if (hint) hint.textContent = 'Line mode: click to add points.';
                lineLocked = false;
            }
        }

        /* Height unit toggle functionality: convert between meters and feet */
        (function () {
            var hiddenMeters = document.getElementById('ObstacleHeight');
            var displayInput = document.getElementById('ObstacleHeightDisplay');
            var unitToggle = document.getElementById('unitToggle');
            var unitText = document.getElementById('unitText');
            var displayValue = document.getElementById('ObstacleHeightValue');
            var valueUnitText = document.getElementById('ObstacleHeightDisplayUnit');

            var M_TO_FT = 3.28084;
            var currentUnit = 'm'; /* 'm' for meters, 'ft' for feet */

            /* Safety guard: skip setup if required elements are missing */
            if (!hiddenMeters || !displayInput || !unitToggle || !unitText) {
                return;
            }

            /* Read validation range from MVC data attributes, fallback to 0-200 meters */
            var minMetersAttr = hiddenMeters ? hiddenMeters.getAttribute('data-val-range-min') : null;
            var maxMetersAttr = hiddenMeters ? hiddenMeters.getAttribute('data-val-range-max') : null;
            var minMeters = (minMetersAttr !== null && minMetersAttr !== '') ? parseFloat(minMetersAttr) : 0;
            var maxMeters = (maxMetersAttr !== null && maxMetersAttr !== '') ? parseFloat(maxMetersAttr) : 200;

            function parseNumber(val) {
                if (val === null || val === undefined) return NaN;
                // Replace comma with dot for decimal if needed
                var s = String(val).replace(',', '.').trim();
                var n = parseFloat(s);
                return isNaN(n) ? NaN : n;
            }

            function roundTo(n, decimals) {
                var p = Math.pow(10, decimals);
                return Math.round(n * p) / p;
            }

            function updateHiddenFromDisplay() {
                var v = parseNumber(displayInput.value);
                if (isNaN(v)) {
                    hiddenMeters.value = '';
                    if (displayValue) {
                        displayValue.textContent = '';
                    }
                    return;
                }
                if (currentUnit === 'm') {
                    hiddenMeters.value = v;
                } else {
                    hiddenMeters.value = roundTo(v / M_TO_FT, 6);
                }
                if (displayValue) {
                    displayValue.textContent = displayInput.value;
                }
            }

            function syncDisplayFromHidden() {
                var m = parseNumber(hiddenMeters.value);
                if (isNaN(m)) {
                    displayInput.value = minMeters;
                    if (displayValue) {
                        displayValue.textContent = displayInput.value;
                    }
                    return;
                }
                if (currentUnit === 'm') {
                    displayInput.value = m;
                } else {
                    displayInput.value = roundTo(m * M_TO_FT, 2);
                }
                if (displayValue) {
                    displayValue.textContent = displayInput.value;
                }
            }

            // Dynamic validation message reflecting the selected unit and server-side bounds
            var valSpan = document.querySelector('span[data-valmsg-for="ObstacleHeight"]');
            function updateValidationMessage() {
                if (!valSpan) return;
                var hasError = valSpan.textContent && valSpan.textContent.trim().length > 0;
                if (!hasError) return;
                if (currentUnit === 'ft') {
                    var minFt = Math.round(minMeters * M_TO_FT);
                    var maxFt = Math.round(maxMeters * M_TO_FT);
                    valSpan.textContent = 'Height must be between ' + minFt + ' and ' + maxFt + ' feet.';
                } else {
                    valSpan.textContent = 'Height must be between ' + minMeters + ' and ' + maxMeters + ' meters.';
                }
            }

            function setUnit(unit) {
                unitText.textContent = unit === 'm' ? 'Meters' : 'Feet';
                if (valueUnitText) {
                    valueUnitText.textContent = unit === 'm' ? 'meters' : 'feet';
                }
                if (displayInput) {
                    displayInput.placeholder = unit === 'm' ? 'e.g., 2.5' : 'e.g., 8.2';
                }
                if (unit === currentUnit) {
                    syncDisplayFromHidden();
                    updateValidationMessage();
                    return;
                }
                // Convert the displayed value to the new unit while keeping the same real height
                currentUnit = unit;
                if (unit === 'm') {
                    displayInput.min = minMeters;
                    displayInput.max = maxMeters;
                    displayInput.step = 0.1;
                } else {
                    displayInput.min = roundTo(minMeters * M_TO_FT, 2);
                    displayInput.max = roundTo(maxMeters * M_TO_FT, 2);
                    displayInput.step = 0.5;
                }
                syncDisplayFromHidden();
                updateValidationMessage();
            }

            // Initialize from server value (meters)
            displayInput.min = minMeters;
            displayInput.max = maxMeters;
            displayInput.step = 0.1;
            setUnit(unitToggle.checked ? 'ft' : 'm');

            // Events
            displayInput.addEventListener('input', function(){
                updateHiddenFromDisplay();
                updateValidationMessage();
            });
            unitToggle.addEventListener('change', function () {
                setUnit(unitToggle.checked ? 'ft' : 'm');
            });

            // Ensure meters posted on submit even if user toggled to feet
            var form = displayInput.form;
            if (form) {
                form.addEventListener('submit', function () {
                    /* Update hidden field from display value before submission */
                    updateHiddenFromDisplay();
                    try {
                        /* Persist obstacle details to localStorage for cross-refresh persistence */
                        var typeEl = document.getElementById('ObstacleType');
                        var widthEl = document.getElementById('ObstacleWidthDisplay');
                        var locRaw = hidden.value ? JSON.parse(hidden.value) : null;

                        if (locRaw) {
                            var obstacles = loadSavedObstacles();
                            var obstacleData = {
                                id: Date.now(),
                                type: typeEl ? typeEl.value : 'Obstacle',
                                height: hiddenMeters && hiddenMeters.value !== '' ? Number(hiddenMeters.value) : null,
                                width: widthEl && widthEl.value !== '' ? Number(widthEl.value) : null
                            };

                            /* Check if this is a Point obstacle */
                            if (locRaw.type === 'Point' && Array.isArray(locRaw.coordinates) && locRaw.coordinates.length === 2) {
                                var lng = Number(locRaw.coordinates[0]);
                                var lat = Number(locRaw.coordinates[1]);

                                if (typeof lat === 'number' && !isNaN(lat) && typeof lng === 'number' && !isNaN(lng)) {
                                    obstacleData.lat = lat;
                                    obstacleData.lng = lng;
                                    obstacles.push(obstacleData);
                                }
                            }
                            /* Check if this is a LineString obstacle */
                            else if (locRaw.type === 'LineString' && Array.isArray(locRaw.coordinates) && locRaw.coordinates.length >= 2) {
                                /* Save complete geometry for line */
                                obstacleData.geometry = {
                                    type: 'LineString',
                                    coordinates: locRaw.coordinates
                                };
                                obstacles.push(obstacleData);
                            }

                            /* Save all obstacles and update map */
                            saveAll(obstacles);
                            renderSavedObstacles();
                        }
                    } catch (_) { /* ignore */ }
                });
            }

            /* Observe validation span changes to update unit-specific error messages */
            if (valSpan && 'MutationObserver' in window) {
                var observer = new MutationObserver(function () { updateValidationMessage(); });
                observer.observe(valSpan, { childList: true, characterData: true, subtree: true });
            }
        })();
        /* End unit toggle */

        /* Toggle fullscreen map view functionality */
        function toggleFullscreenMap() {
            if (!mapWrapper) return;

            var isFullscreen = mapWrapper.classList.contains('map-fullscreen');

            if (isFullscreen) {
                /* Exit fullscreen mode */
                mapWrapper.classList.remove('map-fullscreen');
                if (appBody) {
                    appBody.classList.remove('map-lock');
                }
                // Update icon
                if (minimizeIcon) minimizeIcon.style.display = 'none';
                if (maximizeIcon) maximizeIcon.style.display = 'block';
            } else {
                /* Enter fullscreen mode */
                mapWrapper.classList.add('map-fullscreen');
                if (appBody) {
                    appBody.classList.add('map-lock');
                }
                // Update icon
                if (minimizeIcon) minimizeIcon.style.display = 'block';
                if (maximizeIcon) maximizeIcon.style.display = 'none';
            }

            /* Invalidate map size after transition to ensure proper rendering */
            if (typeof map !== 'undefined' && map && map.invalidateSize) {
                setTimeout(function () { map.invalidateSize(); }, 300);
            }
        }

        /* Add click handler for fullscreen toggle button */
        if (toggleMapButton) {
            toggleMapButton.addEventListener('click', function(e) {
                e.preventDefault();
                e.stopPropagation();
                toggleFullscreenMap();
            });
        }

        /* Initialize icon display based on initial fullscreen state */
        if (mapWrapper && mapWrapper.classList.contains('map-fullscreen')) {
            if (minimizeIcon) minimizeIcon.style.display = 'block';
            if (maximizeIcon) maximizeIcon.style.display = 'none';
        } else {
            if (minimizeIcon) minimizeIcon.style.display = 'none';
            if (maximizeIcon) maximizeIcon.style.display = 'block';
        }

        /* Load and restore existing ObstacleLocation when editing a draft */
        (function() {
            var existingLocation = initialLocation;

            if (existingLocation && typeof existingLocation === 'string' && existingLocation.trim() !== '') {
                try {
                    var geo = JSON.parse(existingLocation);

                    if (geo && geo.type === 'LineString' && Array.isArray(geo.coordinates) && geo.coordinates.length >= 2) {
                        /* Convert from GeoJSON [lng, lat] to Leaflet [lat, lng] format */
                        var latlngs = geo.coordinates.map(function(c) { 
                            return [c[1], c[0]]; 
                        });

                        /* Set to line mode and restore line points */
                        setMode('line');
                        if (modeLine) modeLine.click();

                        /* Restore line state */
                        linePoints = latlngs;
                        lineLocked = true;

                        /* Draw the restored polyline on map */
                        polyline = L.polyline(latlngs, { 
                            color: '#dc2626', 
                            weight: 4 * getScaleForZoom(map.getZoom()), 
                            opacity: 0.8, 
                            lineCap: 'butt' 
                        }).addTo(map);

                        /* Add start and end circle markers */
                        if (latlngs.length > 0) {
                            startCircle = L.circleMarker(latlngs[0], {
                                radius: 4 * getScaleForZoom(map.getZoom()),
                                fillColor: '#10b981',
                                color: '#ffffff',
                                weight: 2,
                                opacity: 1,
                                fillOpacity: 1
                            }).addTo(map);

                            endCircle = L.circleMarker(latlngs[latlngs.length - 1], {
                                radius: 4 * getScaleForZoom(map.getZoom()),
                                fillColor: '#ef4444',
                                color: '#ffffff',
                                weight: 2,
                                opacity: 1,
                                fillOpacity: 1
                            }).addTo(map);
                        }

                        /* Write the restored line back into the form field (setMode() cleared it) */
                        setLocationLine(latlngs);

                        /* Fit map bounds to show entire line */
                        if (polyline) {
                            map.fitBounds(polyline.getBounds(), { padding: [50, 50] });
                        }

                        /* Update hint text */
                        if (hint) {
                            hint.textContent = 'Linje med ' + latlngs.length + ' punkter (lastet fra draft).';
                        }

                        /* Show form section */
                        if (formSection) {
                            formSection.style.display = 'block';
                        }
                    } else if (geo && geo.type === 'Point' && Array.isArray(geo.coordinates) && geo.coordinates.length >= 2) {
                        /* Handle Point type obstacle */
                        var lat = geo.coordinates[1];
                        var lng = geo.coordinates[0];

                        /* Set to point mode and place marker */
                        setMode('point');
                        if (modePoint) modePoint.click();

                        /* Place marker at saved location. placeOrMoveMarker expects a Leaflet LatLng
                           (it reads .lat/.lng) and writes the location back into the form field,
                           which setMode() cleared above. */
                        placeOrMoveMarker(L.latLng(lat, lng));

                        /* Center map on point location */
                        map.setView([lat, lng], 15);

                        /* Show form section */
                        if (formSection) {
                            formSection.style.display = 'block';
                        }
                    }
                } catch (e) {
                    console.warn('Could not parse existing ObstacleLocation:', e);
                }
            }
        })();
})();
