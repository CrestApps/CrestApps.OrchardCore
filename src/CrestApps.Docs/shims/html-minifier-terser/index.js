'use strict';

// Stands in for html-minifier-terser, which has open security advisories and no patched release.
// Docusaurus and html-webpack-plugin depend on it, but this site never calls it: the `future.v4`
// flag in docusaurus.config.js makes the build minify HTML with SWC, and the dev server does not
// minify at all. See the README one folder up.
exports.minify = async function minify() {
  throw new Error(
    'html-minifier-terser is deliberately not installed (see src/CrestApps.Docs/shims/README.md). ' +
      'Keep `future.faster.swcHtmlMinimizer` on, or set SKIP_HTML_MINIFICATION=true.',
  );
};
