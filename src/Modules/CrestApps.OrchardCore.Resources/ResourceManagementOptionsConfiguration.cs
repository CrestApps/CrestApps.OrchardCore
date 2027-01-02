using Microsoft.Extensions.Options;
using OrchardCore.ResourceManagement;

namespace CrestApps.OrchardCore.Resources;

internal sealed class ResourceManagementOptionsConfiguration : IConfigureOptions<ResourceManagementOptions>
{
    private static readonly ResourceManifest _manifest;

    static ResourceManagementOptionsConfiguration()
    {
        _manifest = new ResourceManifest();

        _manifest
            .DefineScript("list-management-ui")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/scripts/list-management-ui.min.js",
                "~/CrestApps.OrchardCore.Resources/scripts/list-management-ui.js"
                )
            .SetVersion("1.0.0");

        // A board of cards in columns (the Boards module's board page); the board's source decides each move.
        _manifest
            .DefineScript("crestapps-board")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/scripts/board.min.js",
                "~/CrestApps.OrchardCore.Resources/scripts/board.js"
                )
            .SetDependencies("Sortable", "bootstrap", "crestapps-session")
            .SetVersion("1.0.0");

        _manifest
            .DefineStyle("crestapps-board")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/styles/board.min.css",
                "~/CrestApps.OrchardCore.Resources/styles/board.css"
                )
            .SetVersion("1.0.0");

        _manifest
            .DefineScript("crestapps-conditions")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/scripts/conditions.min.js",
                "~/CrestApps.OrchardCore.Resources/scripts/conditions.js"
                )
            .SetVersion("1.0.0");

        _manifest
            .DefineScript("item-selector")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/scripts/item-selector.min.js",
                "~/CrestApps.OrchardCore.Resources/scripts/item-selector.js"
                )
            .SetVersion("1.0.0");

        _manifest
            .DefineScript("collapsible-panel")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/scripts/collapsible-panel.min.js",
                "~/CrestApps.OrchardCore.Resources/scripts/collapsible-panel.js"
                )
            .SetVersion("1.0.0");

        // Opens the tab or panel of a field the browser refuses when its form is posted.
        _manifest
            .DefineScript("invalid-field")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/scripts/invalid-field.min.js",
                "~/CrestApps.OrchardCore.Resources/scripts/invalid-field.js"
                )
            .SetVersion("1.0.0");

        // The signature pad of the SignaturePad shape: the signer draws with a finger, a pen or the mouse.
        _manifest
            .DefineScript("signature-pad")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/scripts/signature-pad.min.js",
                "~/CrestApps.OrchardCore.Resources/scripts/signature-pad.js"
                )
            .SetVersion("1.0.0");

        _manifest
            .DefineScript("file-drop")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/scripts/file-drop.min.js",
                "~/CrestApps.OrchardCore.Resources/scripts/file-drop.js"
                )
            .SetVersion("1.0.0");

        _manifest
            .DefineStyle("file-drop")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/styles/file-drop.min.css",
                "~/CrestApps.OrchardCore.Resources/styles/file-drop.css"
                )
            .SetVersion("1.0.0");

        // The editor of an HTML e-mail body with its live preview (EmailHtmlEditor shape). It sets up Orchard Core's Monaco
        // editor itself, and its Liquid completion when the Liquid feature is on, so it depends on neither here.
        _manifest
            .DefineScript("email-html-editor")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/scripts/email-html-editor.min.js",
                "~/CrestApps.OrchardCore.Resources/scripts/email-html-editor.js"
                )
            .SetVersion("1.0.0");

        _manifest
            .DefineStyle("email-html-editor")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/styles/email-html-editor.min.css",
                "~/CrestApps.OrchardCore.Resources/styles/email-html-editor.css"
                )
            .SetVersion("1.0.0");

        _manifest
            .DefineStyle("item-selector")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/styles/item-selector.min.css",
                "~/CrestApps.OrchardCore.Resources/styles/item-selector.css"
                )
            .SetVersion("1.0.0");

        _manifest
            .DefineScript("easymde")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/vendors/easymde/js/easymde.min.js",
                "~/CrestApps.OrchardCore.Resources/vendors/easymde/js/easymde.js"
                )
            .SetVersion("2.21.0");

        _manifest
            .DefineStyle("easymde")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/vendors/easymde/css/easymde.min.css",
                "~/CrestApps.OrchardCore.Resources/vendors/easymde/css/easymde.css"
                )
            .SetVersion("2.21.0");

        // FullCalendar 7 publishes only readable global builds, so the asset build minifies its own copies (Assets.json
        // "minify"). The CDN serves the published files: jsDelivr's on-request .min.js files are generated, so their SRI
        // hashes are not stable. The CSS is no longer part of the script, so the skeleton, the classic theme and its
        // palette are separate styles.
        _manifest
            .DefineScript("fullcalendar")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/vendors/fullcalendar/global.min.js",
                "~/CrestApps.OrchardCore.Resources/vendors/fullcalendar/global.js")
            .SetCdn("https://cdn.jsdelivr.net/npm/fullcalendar@7.2.0/all/global.js")
            .SetCdnIntegrity("sha384-aZSSuc2S6zh3YwzCGu2fJ8ub6pvzRt9rSp8JAgtXrsl8XahHZh5jNBvu0xTUyi1A")
            .SetVersion("7.2.0");

        _manifest
            .DefineScript("fullcalendar-locales")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/vendors/fullcalendar/locales-all.global.min.js",
                "~/CrestApps.OrchardCore.Resources/vendors/fullcalendar/locales-all.global.js")
            .SetCdn("https://cdn.jsdelivr.net/npm/fullcalendar@7.2.0/locales-all/global.js")
            .SetCdnIntegrity("sha384-es36ECQeA3QzOepq+PDferJy5rJTBq5NbLXb8MvkkA31T6a5TcbikqeFo6jiceNL")
            .SetDependencies("fullcalendar")
            .SetVersion("7.2.0");

        // FullCalendar 7 draws nothing without a theme plugin; this registers the classic theme (pair it with the theme and palette styles).
        _manifest
            .DefineScript("fullcalendar-theme")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/vendors/fullcalendar/classic-theme.global.min.js",
                "~/CrestApps.OrchardCore.Resources/vendors/fullcalendar/classic-theme.global.js")
            .SetCdn("https://cdn.jsdelivr.net/npm/fullcalendar@7.2.0/themes/classic/global.js")
            .SetCdnIntegrity("sha384-eWuEQeXgC2bG/jRFhr7Y8+YijSdVsxL8z5mZbVbmm2ArvQHKUA9l7kheOnGizA7h")
            .SetDependencies("fullcalendar")
            .SetVersion("7.2.0");

        _manifest
            .DefineStyle("fullcalendar")
            .SetUrl("~/CrestApps.OrchardCore.Resources/vendors/fullcalendar/skeleton.css")
            .SetCdn("https://cdn.jsdelivr.net/npm/fullcalendar@7.2.0/skeleton.css")
            .SetCdnIntegrity("sha384-sAiytro9xLMfQf8aMNkYmXooOy48ExL6KyR6h0FdHU8RkDL3oPo5Mgrs3VV8hg5M")
            .SetVersion("7.2.0");

        _manifest
            .DefineStyle("fullcalendar-theme")
            .SetUrl("~/CrestApps.OrchardCore.Resources/vendors/fullcalendar/classic-theme.css")
            .SetCdn("https://cdn.jsdelivr.net/npm/fullcalendar@7.2.0/themes/classic/theme.css")
            .SetCdnIntegrity("sha384-7xdhOleh5U1l83HnXFluuwSBJXxV1u0WYlPtv3882h9qe0PfYsxkZrkzfDqPRL6N")
            .SetDependencies("fullcalendar")
            .SetVersion("7.2.0");

        _manifest
            .DefineStyle("fullcalendar-palette")
            .SetUrl("~/CrestApps.OrchardCore.Resources/vendors/fullcalendar/classic-palette.css")
            .SetCdn("https://cdn.jsdelivr.net/npm/fullcalendar@7.2.0/themes/classic/palette.css")
            .SetCdnIntegrity("sha384-ZVMVedBHzTDHyYOB536g9vj90JK6iE3grgxYuRXO8bt7J+nvVgzqbkXn2tP4s+El")
            .SetDependencies("fullcalendar-theme")
            .SetVersion("7.2.0");

        // Leaflet maps, with marker clusters and Geoman drawing, all MIT. The crestapps-map wrapper reads the site's
        // tile settings from the map element.
        _manifest
            .DefineScript("leaflet")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/vendors/leaflet/leaflet.js",
                "~/CrestApps.OrchardCore.Resources/vendors/leaflet/leaflet-src.js")
            .SetCdn(
                "https://cdn.jsdelivr.net/npm/leaflet@1.9.4/dist/leaflet.js",
                "https://cdn.jsdelivr.net/npm/leaflet@1.9.4/dist/leaflet-src.js")
            .SetCdnIntegrity(
                "sha384-cxOPjt7s7Iz04uaHJceBmS+qpjv2JkIHNVcuOrM+YHwZOmJGBXI00mdUXEq65HTH",
                "sha384-4aETf8z71hiSsoK0xYsa5JtiJHfL3h7uMAsZ2QYOLvcySDL/cEDfdLt0SaBypTQZ")
            .SetVersion("1.9.4");

        _manifest
            .DefineStyle("leaflet")
            .SetUrl("~/CrestApps.OrchardCore.Resources/vendors/leaflet/leaflet.css")
            .SetCdn("https://cdn.jsdelivr.net/npm/leaflet@1.9.4/dist/leaflet.css")
            .SetCdnIntegrity("sha384-sHL9NAb7lN7rfvG5lfHpm643Xkcjzp4jFvuavGOndn6pjVqS6ny56CAt3nsEVT4H")
            .SetVersion("1.9.4");

        _manifest
            .DefineScript("leaflet-markercluster")
            .SetUrl("~/CrestApps.OrchardCore.Resources/vendors/leaflet-markercluster/leaflet.markercluster-global.js")
            .SetCdn("https://cdn.jsdelivr.net/npm/leaflet.markercluster@2.0.0/dist/leaflet.markercluster-global.js")
            .SetCdnIntegrity("sha384-8bSWi+BY0Ba1dHvZVweWcFgU3Q2L6cOqMlEbsJs6Sr3v2UYb7LJkgyM1SwOXCB00")
            .SetDependencies("leaflet")
            .SetVersion("2.0.0");

        // Leaflet.markercluster 2.0 folded MarkerCluster.css into the script, so only the default cluster icon styles remain.
        _manifest
            .DefineStyle("leaflet-markercluster-default")
            .SetUrl("~/CrestApps.OrchardCore.Resources/vendors/leaflet-markercluster/MarkerCluster.Default.css")
            .SetCdn("https://cdn.jsdelivr.net/npm/leaflet.markercluster@2.0.0/dist/MarkerCluster.Default.css")
            .SetCdnIntegrity("sha384-u100buNPLO8vkOwweENXaeYfG5j35gJ0Z44SlyRaFlxvmGzJthz7LUxQuZmEmKXy")
            .SetDependencies("leaflet")
            .SetVersion("2.0.0");

        _manifest
            .DefineScript("leaflet-geoman")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/vendors/leaflet-geoman/leaflet-geoman.min.js",
                "~/CrestApps.OrchardCore.Resources/vendors/leaflet-geoman/leaflet-geoman.js")
            .SetCdn(
                "https://cdn.jsdelivr.net/npm/@geoman-io/leaflet-geoman-free@2.20.9/dist/leaflet-geoman.min.js",
                "https://cdn.jsdelivr.net/npm/@geoman-io/leaflet-geoman-free@2.20.9/dist/leaflet-geoman.js")
            .SetCdnIntegrity(
                "sha384-CtV/nxayDMRlDEsj59fOiHgZYntsdivGwdwPGXj7mwCL3at5XZEe9k9bmmvx8uCj",
                "sha384-qfjIOOX77M9SsdLoiaIOi5WwZRdSmmoI1ENKzjHA/Fwn+If+lo+6jLE1Jfy45MZ7")
            .SetDependencies("leaflet")
            .SetVersion("2.20.9");

        _manifest
            .DefineStyle("leaflet-geoman")
            .SetUrl("~/CrestApps.OrchardCore.Resources/vendors/leaflet-geoman/leaflet-geoman.css")
            .SetCdn("https://cdn.jsdelivr.net/npm/@geoman-io/leaflet-geoman-free@2.20.9/dist/leaflet-geoman.css")
            .SetCdnIntegrity("sha384-++juJE6hRzkkV4Ri9H2C+3yjCTdEk4PaZxptm3cpgKKjuMcAHErn35Q/0sGitZCR")
            .SetDependencies("leaflet")
            .SetVersion("2.20.9");

        _manifest
            .DefineScript("crestapps-map")
            .SetUrl("~/CrestApps.OrchardCore.Resources/scripts/crestapps-map.min.js", "~/CrestApps.OrchardCore.Resources/scripts/crestapps-map.js")
            .SetDependencies("leaflet")
            .SetVersion("1.0.0");

        // The shared browser helpers, exposed as window.crestapps: html.escape, text.format, http.request (with the
        // antiforgery token) and confirm, which also binds <form data-confirm> and <form data-once>.
        _manifest
            .DefineScript("crestapps-browser")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/scripts/crestapps-browser.min.js",
                "~/CrestApps.OrchardCore.Resources/scripts/crestapps-browser.js")
            .SetVersion("1.0.0");

        _manifest
            .DefineScript("d3")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/vendors/d3/d3.min.js",
                "~/CrestApps.OrchardCore.Resources/vendors/d3/d3.js")
            .SetVersion("7.9.2");

        _manifest
            .DefineScript("d3-flextree")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/vendors/d3-flextree/d3-flextree.min.js",
                "~/CrestApps.OrchardCore.Resources/vendors/d3-flextree/d3-flextree.js")
            .SetDependencies("d3")
            .SetVersion("2.1.2");

        // Draws organization charts: boxes linked as a tree, with zoom, pan, expand and collapse.
        _manifest
            .DefineScript("d3-org-chart")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/vendors/d3-org-chart/d3-org-chart.min.js",
                "~/CrestApps.OrchardCore.Resources/vendors/d3-org-chart/d3-org-chart.js")
            .SetDependencies("d3", "d3-flextree")
            .SetVersion("3.1.1");

        _manifest
            .DefineScript("chart.js")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/vendors/chartjs/chart.min.js",
                "~/CrestApps.OrchardCore.Resources/vendors/chartjs/chart.js")
            .SetCdn(
                "https://cdn.jsdelivr.net/npm/chart.js@4.6.3/dist/chart.umd.min.js",
                "https://cdn.jsdelivr.net/npm/chart.js@4.6.3/dist/chart.umd.js")
            .SetCdnIntegrity(
                "sha384-15+MaZPOQzB6LgzespevqKOM2SRE6r5627BhWsFOtm0OQQS0adbw35Gsmt3mxPVE",
                "sha384-TX/f1lZ1ZdNiOfK82U+1WdqZ2ROz/gZ1YoyFc8Dpf0ufPTgbFQHjAG1Ef1U5hGGo")
            .SetVersion("4.6.3");

        // Enlarges a figure in a chat answer when it is clicked. The chat script wires it only when it is
        // present, so a surface that does not reference this simply keeps its thumbnails as they are. The
        // library injects the styles it needs itself, which is why there is no stylesheet beside it.
        _manifest
            .DefineScript("medium-zoom")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/vendors/medium-zoom/medium-zoom.min.js",
                "~/CrestApps.OrchardCore.Resources/vendors/medium-zoom/medium-zoom.js")
            .SetCdn(
                "https://cdn.jsdelivr.net/npm/medium-zoom@1.1.2/dist/medium-zoom.min.js",
                "https://cdn.jsdelivr.net/npm/medium-zoom@1.1.2/dist/medium-zoom.js")
            .SetCdnIntegrity(
                "sha384-kRRREbu8lthVytGQVverh9PZPe8fRyg3vK2wO1w0kyeSqE7UfEdXhV/fWfaW/h3A",
                "sha384-7KxaJDzDYRpfOKTboMJI8g7qZvglV6FI/prS97or1Yqj/9DtTLVj5m6WHSxAQHRb")
            .SetVersion("1.1.2");

        _manifest
            .DefineScript("marked")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/scripts/marked.min.js",
                "~/CrestApps.OrchardCore.Resources/scripts/marked.js")
            .SetCdn(
                "https://cdn.jsdelivr.net/npm/marked@18.4.4/lib/marked.umd.min.js",
                "https://cdn.jsdelivr.net/npm/marked@18.4.4/lib/marked.umd.js")
            .SetCdnIntegrity(
                "sha384-L0/eWK0WUnTK2hyV1XZ9A6/pg2gVKbctpUIw5avFqRJ++xBuwPS1oasI4nzvOk/6",
                "sha384-jNEnTuqSGgoM4cVRjeXME34uTqvv20hwdAqBzDjqmbTZwzOIJeKLFnuBpgC8yIYU")
            .SetVersion("18.4.4");

        _manifest
            .DefineScript("flatpickr")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/vendors/flatpickr/js/flatpickr.min.js",
                "~/CrestApps.OrchardCore.Resources/vendors/flatpickr/js/flatpickr.js")
            .SetCdn(
                "https://cdn.jsdelivr.net/npm/flatpickr@4.6.13/dist/flatpickr.min.js",
                "https://cdn.jsdelivr.net/npm/flatpickr@4.6.13/dist/flatpickr.js")
            .SetCdnIntegrity(
                "sha384-5JqMv4L/Xa0hfvtF06qboNdhvuYXUku9ZrhZh3bSk8VXF0A/RuSLHpLsSV9Zqhl6",
                "sha384-sWZVghjWvu7FLPv6FOuk8kWJYnlZApKfPfxhdPgM1gcwvD0ys/iFrhE3Xr76HJV3")
             .SetVersion("4.6.13");

        _manifest
            .DefineStyle("flatpickr")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/vendors/flatpickr/css/flatpickr.min.css",
                "~/CrestApps.OrchardCore.Resources/vendors/flatpickr/css/flatpickr.css")
            .SetCdn(
                "https://cdn.jsdelivr.net/npm/flatpickr@4.6.13/dist/flatpickr.min.css",
                "https://cdn.jsdelivr.net/npm/flatpickr@4.6.13/dist/flatpickr.css")
            .SetCdnIntegrity(
                "sha384-RkASv+6KfBMW9eknReJIJ6b3UnjKOKC5bOUaNgIY778NFbQ8MtWq9Lr/khUgqtTt",
                "sha384-yZJTFrEonRJZCAOT8RI6Q12BmNsdWPcTLondUlDBlBeaV33YLSDEp0HiKMJn/sPJ")
             .SetVersion("4.6.13");

        _manifest
            .DefineScript("flatpickr-culture")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/scripts/flatpickr-culture.min.js",
                "~/CrestApps.OrchardCore.Resources/scripts/flatpickr-culture.js")
            .SetVersion("1.0.2");

        _manifest
            .DefineScript("date-range-picker")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/scripts/date-range-picker.min.js",
                "~/CrestApps.OrchardCore.Resources/scripts/date-range-picker.js")
            .SetDependencies("flatpickr", "flatpickr-culture")
            .SetVersion("1.0.0");

        _manifest
            .DefineScript("tool-instance-parameters")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/scripts/tool-instance-parameters.min.js",
                "~/CrestApps.OrchardCore.Resources/scripts/tool-instance-parameters.js")
            .SetVersion("1.0.0");

        // Tells the person that their session ended while the page was open, and stops what the page asks for on its own.
        // The SessionNotice view component puts its texts on the page.
        _manifest
            .DefineScript("crestapps-session")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/scripts/session.min.js",
                "~/CrestApps.OrchardCore.Resources/scripts/session.js")
            .SetVersion("1.0.0");

        // Ties the AI chats on a page to the person's session: typing counts as activity, and a message written after
        // the session ended stays in the box.
        _manifest
            .DefineScript("chat-session")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/scripts/chat-session.min.js",
                "~/CrestApps.OrchardCore.Resources/scripts/chat-session.js")
            .SetDependencies("crestapps-session")
            .SetVersion("1.0.0");

        // Add and Remove buttons for the rows of a list edited in a form ([data-repeater] markup, rows bound
        // through the ".Index" hidden field); see the README.
        _manifest
            .DefineScript("crestapps-repeater")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/scripts/repeater.min.js",
                "~/CrestApps.OrchardCore.Resources/scripts/repeater.js")
            .SetVersion("1.0.0");

        // The filters of an admin list's toolbar (the AdminListFilters shape): a filter picked applies at once. Shared by
        // every module's admin lists; "commerce-admin-list" is its earlier name, kept for themes and modules that use it.
        foreach (var name in new[] { "crestapps-admin-list-filters", "commerce-admin-list" })
        {
            _manifest
                .DefineScript(name)
                .SetUrl(
                    "~/CrestApps.OrchardCore.Resources/scripts/admin-list-filters.min.js",
                    "~/CrestApps.OrchardCore.Resources/scripts/admin-list-filters.js")
                .SetDependencies("bootstrap-select")
                .SetVersion("1.0.0");
        }

        _manifest
            .DefineScript("dompurify")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/vendors/dompurify/purify.min.js",
                "~/CrestApps.OrchardCore.Resources/vendors/dompurify/purify.js")
            .SetCdn(
                "https://cdn.jsdelivr.net/npm/dompurify@3.5.2/dist/purify.min.js",
                "https://cdn.jsdelivr.net/npm/dompurify@3.5.2/dist/purify.js")
            .SetCdnIntegrity(
                "sha384-Zde7GXYEqivtf6MDEdlJYlSvFw8HvMuFNe97MxA/ZaALvsMNSB/+vUheqcIZyTlL",
                "sha384-R3MeJtNnd0jJDszluPHL+t5S8JQ2rJK7Iy2kYRf6jOP97i9156GWBwMUmSfRF5d8")
            .SetVersion("3.5.2");

        _manifest
            .DefineScript("highlightjs")
            .SetCdn(
                "https://cdnjs.cloudflare.com/ajax/libs/highlight.js/11.13.0/highlight.min.js",
                "https://cdnjs.cloudflare.com/ajax/libs/highlight.js/11.13.0/highlight.min.js")
            .SetCdnIntegrity(
                "sha384-UMsiOjbmGv1ol2vjUtOTDPN71jmOgxg9XMx1COgalJlvYvOoWBCdSHphcif+1FuY",
                "sha384-UMsiOjbmGv1ol2vjUtOTDPN71jmOgxg9XMx1COgalJlvYvOoWBCdSHphcif+1FuY")
            .SetVersion("11.13.0");

        _manifest
            .DefineStyle("highlightjs")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/vendors/highlightjs/css/highlightjs.min.css",
                "~/CrestApps.OrchardCore.Resources/vendors/highlightjs/css/highlightjs.css")
            .SetCdn(
                "https://cdnjs.cloudflare.com/ajax/libs/highlight.js/11.13.0/styles/github.min.css",
                "https://cdnjs.cloudflare.com/ajax/libs/highlight.js/11.13.0/styles/github.css")
            .SetCdnIntegrity(
                "sha384-eFTL69TLRZTkNfYZOLM+G04821K1qZao/4QLJbet1pP4tcF+fdXq/9CdqAbWRl/L",
                "sha384-Uhn9VRzdRxBVYRT2aPFl8ECva7znqyZwWiqpE3v4GTBe8y2XrpwTWZtU1U5vujcN")
            .SetVersion("11.13.0");

        _manifest
            .DefineScript("technical-name-generator")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/vendors/crestapps/technical-name-generator.min.js",
                "~/CrestApps.OrchardCore.Resources/vendors/crestapps/technical-name-generator.js")
            .SetCdn(
                AIChatUiCdn.DistUrl + "technical-name-generator.min.js",
                AIChatUiCdn.DistUrl + "technical-name-generator.js")
            .SetCdnIntegrity(
                "sha384-Zc2TmkYhTPR4KgCLzukSkIjcP8Mk8kKaNpgxe4tOQ3zjEtULuT+SfwJrIBZcWE83",
                "sha384-ToYobs3rgzYMvo5vROB0vunXnrH9TwgjlNTdtF7M474UAi+kosW2hWJ9NGrLtTNC")
            .SetVersion("2.0.0");

        _manifest
            .DefineScript("document-drop-zone")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/vendors/crestapps/document-drop-zone.min.js",
                "~/CrestApps.OrchardCore.Resources/vendors/crestapps/document-drop-zone.js")
            .SetCdn(
                AIChatUiCdn.DistUrl + "document-drop-zone.min.js",
                AIChatUiCdn.DistUrl + "document-drop-zone.js")
            .SetCdnIntegrity(
                "sha384-5uWEhNLrX3CyRDnVAJ+mB4Dhce6q8LWJdeBoR90wLqLwecu7qxurs9pioWrXry5Q",
                "sha384-DZq1uFyhOjvdAYUjz0P/WHoqb/EsuWIgiWWNKAs6F+gEFGulzW268fiw//RbWBwV")
            .SetVersion("2.0.0");

        _manifest
            .DefineStyle("document-drop-zone")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/vendors/crestapps/document-drop-zone.min.css",
                "~/CrestApps.OrchardCore.Resources/vendors/crestapps/document-drop-zone.css")
            .SetCdn(
                AIChatUiCdn.DistUrl + "document-drop-zone.min.css",
                AIChatUiCdn.DistUrl + "document-drop-zone.css")
            .SetCdnIntegrity(
                "sha384-uhWXOg2ne5vxdN8I8NlkJHp4hYJRl0zo/MNL4WIqqKmQ99kyj2X+oa8qgyN1hJz4",
                "sha384-7EkQyDspjDERXdaZJSx2NXgCWPazJJvWSpTjFP87VLIBTNuSbX7mB2Dl1T4mgFo3")
            .SetVersion("2.0.0");

        // Shared marker reader (window.CoreAIChatMarkers), consumed by the AI chat and chat interaction
        // apps. A model writes [doc:N], [fig:N], [chart:{...}] and [tbl:N] rather than addresses, and this
        // turns those labels back into citations, pictures, charts and tables.
        //
        // It depends on chart.js because an expanded [chart:{...}] marker is drawn onto a canvas, and it
        // must load before the chat apps that read it -- which is what their own dependency on it ensures.
        _manifest
            .DefineScript("chat-markers")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/vendors/crestapps/chat-markers.min.js",
                "~/CrestApps.OrchardCore.Resources/vendors/crestapps/chat-markers.js")
            .SetCdn(
                AIChatUiCdn.DistUrl + "chat-markers.min.js",
                AIChatUiCdn.DistUrl + "chat-markers.js")
            .SetCdnIntegrity(
                "sha384-yZJw8VHAL+oGSYUuDhLiyQ1GlurItiIxH6dVxovTEvAGp6p6rkNy60W2YTMj/5GU",
                "sha384-6vy5o/5/M4hiD8sJh2oeLEXnOMJg430GWPShN4pvw8FqhZlymYMda1fOo+pwZyUR")
            .SetDependencies("chart.js")
            .SetVersion("2.0.0");

        // Keeps a model's answer from carrying a chat configuration that the chat apps would start (and whose template
        // Vue would compile): DOMPurify drops the chat attributes and ids from answers, and anything added inside a
        // mounted chat loses its auto-start attributes before the apps' watchers see it. It is this repository's own
        // script, so it applies whether the chat apps load locally or from the CDN. The AIChatApp and
        // ChatInteractionApp scripts depend on it, so it always loads before them.
        _manifest
            .DefineScript("chat-output-guard")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/scripts/chat-output-guard.min.js",
                "~/CrestApps.OrchardCore.Resources/scripts/chat-output-guard.js")
            .SetDependencies("dompurify")
            .SetVersion("1.0.0");

        // Shared message queue (window.CoreAIChatQueue), consumed by the AI chat and chat interaction apps. It
        // keeps the messages the user sends while the AI is still answering, as cards above the message box, and
        // sends them in order. A chat app attaches it when it is on the page, so it must load before them; without
        // it a chat takes one message at a time.
        _manifest
            .DefineScript("chat-queue")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/vendors/crestapps/chat-queue.min.js",
                "~/CrestApps.OrchardCore.Resources/vendors/crestapps/chat-queue.js")
            .SetCdn(
                AIChatUiCdn.DistUrl + "chat-queue.min.js",
                AIChatUiCdn.DistUrl + "chat-queue.js")
            .SetCdnIntegrity(
                "sha384-A5LbI56Xamxl1nTxYYALvEQuzlUarR6SdQFJkFdsLLq6xLbN9tUujynzU6ouV9VW",
                "sha384-w0rDeUO77GxjMwZEHikxKMo0UOQCtWz7QhgS/LGxoqu8ETZe2H2Re3SXvrlTckxU")
            .SetVersion("2.0.0");

        // Shared image carousel (window.CoreAIChatImageCarousel), consumed by the AI chat and chat interaction
        // apps. When an answer shows two or more pictures in a row -- the slides, sheets or pages a document
        // preview returns -- they are stacked into one swipeable carousel instead of running down the
        // conversation one full-size picture after another. The chat apps call it while rendering a message, so
        // it must load before them; their script and the AIChatApp style depend on these two resources.
        _manifest
            .DefineScript("chat-image-carousel")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/vendors/crestapps/chat-image-carousel.min.js",
                "~/CrestApps.OrchardCore.Resources/vendors/crestapps/chat-image-carousel.js")
            .SetCdn(
                AIChatUiCdn.DistUrl + "chat-image-carousel.min.js",
                AIChatUiCdn.DistUrl + "chat-image-carousel.js")
            .SetCdnIntegrity(
                "sha384-lSSKELIUizNjrxgGMo348lzgxCy5xAY+ZXMPm2DF8ufnNZ5TQIRJUYEU6paZ/jFe",
                "sha384-ilxIg5t0u5ewopHo/z96poSd83TgGKpev83A1NZTDkP8OhMIx9UDi/nX3uMpf904")
            .SetVersion("2.0.0");

        _manifest
            .DefineStyle("chat-image-carousel")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/vendors/crestapps/chat-image-carousel.min.css",
                "~/CrestApps.OrchardCore.Resources/vendors/crestapps/chat-image-carousel.css")
            .SetCdn(
                AIChatUiCdn.DistUrl + "chat-image-carousel.min.css",
                AIChatUiCdn.DistUrl + "chat-image-carousel.css")
            .SetCdnIntegrity(
                "sha384-XPf/H/4AElPqA5SilokHY367LEiUxxGmbiNqDvTYQ8hES11gMK2jc0mmz/PvIwM0",
                "sha384-DS8vKz5LDVJ+6SYgNE7cqC8nhYxo3Mj28PaoK0mLVo5Z0ayBSlkskgkRGQgNsn3a")
            .SetVersion("2.0.0");

        // Shared realtime (speech-to-speech) audio controller (window.CoreAIRealtime), consumed by the AI
        // chat and chat interaction apps. Registered once here; those features depend on this resource.
        _manifest
            .DefineScript("realtime-audio")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/vendors/crestapps/realtime-audio.min.js",
                "~/CrestApps.OrchardCore.Resources/vendors/crestapps/realtime-audio.js")
            .SetCdn(
                AIChatUiCdn.DistUrl + "realtime-audio.min.js",
                AIChatUiCdn.DistUrl + "realtime-audio.js")
            .SetCdnIntegrity(
                "sha384-LBYvD8NHyBXKoHVLC4o2Wjuhs8gXWtazLtKofZFwKxZFGNhJwpDFymcISXRS3rEA",
                "sha384-JgUYrpMdC6FscKu79pfzvJmWbfHcbyzXMh6MmRtiY8VhSYNE1rrvWa/cxY1tb1bs")
            .SetDependencies("signalr", "dompurify")
            .SetVersion("2.0.0");

        _manifest
            .DefineStyle("intl-tel-input")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/vendors/intl-tel-input/css/intlTelInput.min.css",
                "~/CrestApps.OrchardCore.Resources/vendors/intl-tel-input/css/intlTelInput.css")
            .SetCdn(
                "https://cdn.jsdelivr.net/npm/intl-tel-input@29.5.13/dist/css/intlTelInput.min.css",
                "https://cdn.jsdelivr.net/npm/intl-tel-input@29.5.13/dist/css/intlTelInput.css")
            .SetCdnIntegrity(
                "sha384-khdvUrzJNN6Jw9yHboN6430RRijNf+nAlKcZv0a5IrkTjwZpwgJ9fzD3kjbqhOyZ",
                "sha384-BPZgbBF5WUPWbgU/jIcv1eaHN6oD4pp2sywLufUYtHS90m6MqJnH687yeNPC/W/l")
            .SetVersion("29.5.13");

        _manifest
            .DefineScript("intl-tel-input")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/vendors/intl-tel-input/js/intlTelInputWithUtils.min.js",
                "~/CrestApps.OrchardCore.Resources/vendors/intl-tel-input/js/intlTelInputWithUtils.js")
            .SetCdn(
                "https://cdn.jsdelivr.net/npm/intl-tel-input@29.5.13/dist/js/intlTelInputWithUtils.min.js",
                "https://cdn.jsdelivr.net/npm/intl-tel-input@29.5.13/dist/js/intlTelInputWithUtils.js")
            .SetCdnIntegrity(
                "sha384-xjRjVM3TwrbhoJG/1ZOtDfC7e5x+GOgPdSz55wrFt5YRDgT6xNufCHWF37Y/SoXB",
                "sha384-1uGWlOse9CAOwM0Z4VIBkheZdJUXdzGaAceEWZmN8C64zfv46ruA+qMy+d7FAXvq")
            .SetVersion("29.5.13");

        // SIP.js is distributed as ES modules only from 0.16+; this is a browser IIFE bundle of
        // sip.js@0.21.2 exposing window.SIP for the soft phone's WebRTC adapter, built from the module's
        // package.json by the "sip.js" group in Assets.json. No public CDN serves this exact bundle, so it
        // is vendored locally only.
        _manifest
            .DefineScript("sip.js")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/vendors/sip.js/sip.min.js",
                "~/CrestApps.OrchardCore.Resources/vendors/sip.js/sip.js")
            .SetVersion("0.21.2");

        // The Telnyx WebRTC SDK ships as CommonJS/ESM only; this is a browser IIFE bundle of
        // @telnyx/webrtc@2.27.9 exposing window.TelnyxWebRTC (with TelnyxRTC, Call, TELNYX_ICE_SERVERS, ...)
        // for the soft phone's Telnyx browser audio adapter, built from the module's package.json by the
        // "telnyx-webrtc" group in Assets.json. No public CDN serves this exact bundle, so it is vendored
        // locally only.
        _manifest
            .DefineScript("telnyx-webrtc")
            .SetUrl(
                "~/CrestApps.OrchardCore.Resources/vendors/telnyx-webrtc/telnyx-webrtc.min.js",
                "~/CrestApps.OrchardCore.Resources/vendors/telnyx-webrtc/telnyx-webrtc.js")
            .SetVersion("2.29.0");
    }

    /// <summary>
    /// Configures the .
    /// </summary>
    /// <param name="options">The options.</param>
    public void Configure(ResourceManagementOptions options)
    {
        options.ResourceManifests.Add(_manifest);
    }
}
