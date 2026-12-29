/*
 * The page with the layers of an appearance profile and its widgets: drag a widget to another place or zone, take the
 * move back, and select layers to see which widgets are in them.
 */
(function () {
    'use strict';

    var zones = document.querySelector('[data-appearance-zones]');

    if (!zones) {
        return;
    }

    var moved = document.querySelector('[data-appearance-moved]');
    var failed = document.querySelector('[data-appearance-move-failed]');
    var undo = null;

    function getZone(list) {
        return list.closest('[data-appearance-zone]').dataset.appearanceZone;
    }

    function save(itemId, zone, index) {
        var body = new URLSearchParams();

        body.set('__RequestVerificationToken', zones.querySelector('input[name="__RequestVerificationToken"]').value);
        body.set('itemId', itemId);
        body.set('zone', zone);
        body.set('index', String(index));

        return fetch(zones.dataset.moveUrl, { method: 'POST', body: body, headers: { 'X-Requested-With': 'XMLHttpRequest' } }).then(function (response) {
            if (!response.ok) {
                throw new Error('The widget was not moved: ' + response.status);
            }
        });
    }

    // The card says that the profile has changes from now on, and has the button that publishes them.
    function refreshSummary() {
        var selector = '[data-appearance-profile-summary]';

        return fetch(window.location.href).then(function (response) {
            return response.text();
        }).then(function (page) {
            var summary = new DOMParser().parseFromString(page, 'text/html').querySelector(selector);

            if (summary) {
                document.querySelector(selector).replaceWith(document.adoptNode(summary));
            }
        });
    }

    function showFailure() {
        moved.classList.add('d-none');
        failed.classList.remove('d-none');
    }

    zones.querySelectorAll('[data-appearance-widgets]').forEach(function (list) {
        window.Sortable.create(list, {
            group: 'appearance-widgets',
            animation: 150,
            // On a touch screen, press a moment to drag, so the page still scrolls.
            delay: 200,
            delayOnTouchOnly: true,
            filter: 'a, button, .dropdown-menu',
            preventOnFilter: false,
            onEnd: function (event) {
                if (event.from === event.to && event.oldIndex === event.newIndex) {
                    return;
                }

                var before = { itemId: event.item.dataset.itemId, zone: getZone(event.from), index: event.oldIndex };

                save(before.itemId, getZone(event.to), event.newIndex).then(function () {
                    undo = before;
                    failed.classList.add('d-none');
                    moved.classList.remove('d-none');

                    return refreshSummary();
                }).catch(showFailure);
            },
        });
    });

    document.querySelector('[data-appearance-undo]').addEventListener('click', function () {
        if (undo) {
            save(undo.itemId, undo.zone, undo.index).then(function () {
                window.location.reload();
            }).catch(showFailure);
        }
    });

    document.querySelector('[data-appearance-layers]').addEventListener('change', function (event) {
        if (event.target.name !== 'itemIds') {
            return;
        }

        zones.querySelectorAll('[data-layer-id="' + event.target.value + '"]').forEach(function (item) {
            item.classList.toggle('list-group-item-info', event.target.checked);
        });
    });
})();
