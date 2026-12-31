# Package stand-ins

## html-minifier-terser

Every release of `html-minifier-terser` up to the latest (8.0.0) has open security advisories, and
there is no patched release to upgrade to. `@docusaurus/core` pulls it in through
`@docusaurus/bundler` and `html-webpack-plugin`, but this site never runs it:

- `docusaurus build` minifies HTML with SWC, because `future.v4` in `docusaurus.config.js` turns on
  `future.faster.swcHtmlMinimizer`.
- `docusaurus start` does not minify.

So `package.json` replaces it, through `overrides`, with the local package in
`html-minifier-terser/`, which only throws if something calls it.

Remove the stand-in (the dependency, the override and this folder) once a patched release exists and
Docusaurus accepts it, or once Docusaurus no longer depends on the package.
