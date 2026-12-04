// Felles oppførsel for alle sider. Styres av data-attributter i markupen i stedet for
// inline onclick-handlere, slik at Content Security Policy kan forby inline-skript.
//
//   data-confirm="Melding"        Spør brukeren før knappen/lenken utføres.
//   data-modal                    Markerer roten til en dialog (lukkes ved klikk på bakgrunnen).
//   data-modal-open="id"          Åpner dialogen med gitt id. Har knappen også data-report-id,
//                                 settes verdien i dialogskjemaets skjulte id-felt.
//   data-modal-close="id"         Lukker dialogen og nullstiller skjemaet i den.
//   Escape                        Lukker åpen dialog.
(function () {
    'use strict';

    function openModal(modal, opener) {
        var reportId = opener && opener.getAttribute('data-report-id');
        if (reportId) {
            var idInput = modal.querySelector('input[name="id"]');
            if (idInput) {
                idInput.value = reportId;
            }
        }

        modal.classList.remove('hidden');
        modal.classList.add('flex');
        document.body.classList.add('overflow-hidden');

        var firstField = modal.querySelector('textarea, input:not([type="hidden"]), select');
        if (firstField) {
            firstField.focus();
        }
    }

    function closeModal(modal) {
        modal.classList.add('hidden');
        modal.classList.remove('flex');
        document.body.classList.remove('overflow-hidden');

        var form = modal.querySelector('form');
        if (form) {
            form.reset();
        }
    }

    // Bekreftelse kjøres i capture-fasen, før skjemaet sendes eller andre handlere kjører.
    document.addEventListener('click', function (event) {
        var element = event.target.closest('[data-confirm]');
        if (element && !window.confirm(element.getAttribute('data-confirm'))) {
            event.preventDefault();
            event.stopImmediatePropagation();
        }
    }, true);

    document.addEventListener('click', function (event) {
        var opener = event.target.closest('[data-modal-open]');
        if (opener) {
            var target = document.getElementById(opener.getAttribute('data-modal-open'));
            if (target) {
                event.preventDefault();
                openModal(target, opener);
            }
            return;
        }

        var closer = event.target.closest('[data-modal-close]');
        if (closer) {
            var modal = document.getElementById(closer.getAttribute('data-modal-close'));
            if (modal) {
                event.preventDefault();
                closeModal(modal);
            }
            return;
        }

        // Klikk direkte på bakgrunnen (ikke innholdet) lukker dialogen.
        if (event.target.hasAttribute && event.target.hasAttribute('data-modal')) {
            closeModal(event.target);
        }
    });

    document.addEventListener('keydown', function (event) {
        if (event.key !== 'Escape') {
            return;
        }
        document.querySelectorAll('[data-modal]:not(.hidden)').forEach(closeModal);
    });
})();
