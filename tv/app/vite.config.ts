import { defineConfig, type Plugin } from 'vite';
import react from '@vitejs/plugin-react';
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { withFlexGapFallback } from './src/design/flexGap';

// The product version comes from VERSION at the repository root. tv/packaging/build.sh
// passes APP_VERSION, which adds "-dev" for development packages.
const version = process.env.APP_VERSION || readFileSync(new URL('../../VERSION', import.meta.url), 'utf8').trim();
if (!version) throw new Error('VERSION is empty');

// A release build (APP_RELEASE=1) takes nothing from tv/app/.env* files or from VITE_*
// variables in the environment: those switch on development features.
const release = process.env.APP_RELEASE === '1';
if (release) {
  const leaked = Object.keys(process.env).filter((name) => name.startsWith('VITE_'));
  if (leaked.length) throw new Error('release build with ' + leaked.join(', ') + ' set');
}

// The Tizen web runtime loads the widget from file://, where module scripts and
// crossorigin requests are refused: ship one classic deferred script instead.
function tizenWidget(): Plugin {
  return {
    name: 'tizen-widget',
    apply: 'build',
    transformIndexHtml: {
      order: 'post',
      handler: (html) =>
        html.replace(/<script type="module" crossorigin/g, '<script defer').replace(/ crossorigin/g, ''),
    },
  };
}

// The launcher's content security policy, also written into the page itself. It matches
// tv/packaging/config.xml; a development build that reports to a computer may reach that
// computer only (posts and test-pattern videos), as pack.py allows in that build's
// config.xml. Only built pages carry it: the dev server injects inline scripts it would block.
function contentSecurityPolicy(): string {
  const report = process.env.VITE_REPORT_URL;
  const origin = report ? new URL(report).origin : '';
  return [
    "default-src 'self'",
    "img-src 'self'",
    "style-src 'self' 'unsafe-inline'", // React's style props
    origin ? 'connect-src ' + origin : "connect-src 'none'",
    "object-src 'none'",
    "base-uri 'none'",
    ...(origin ? ['media-src ' + origin] : []),
  ].join('; ');
}

function csp(): Plugin {
  return {
    name: 'csp',
    apply: 'build',
    transformIndexHtml: () => [
      {
        tag: 'meta',
        injectTo: 'head-prepend',
        attrs: { 'http-equiv': 'Content-Security-Policy', content: contentSecurityPolicy() },
      },
    ],
  };
}

// TVs from before 2022 run an older Chromium: Tizen 5.0 has 63, 5.5 has 69 and 6.0 has 76.
// The bundle is built for the oldest, and flex gaps get a margin fallback (src/design/flexGap.ts).
function flexGapFallback(): Plugin {
  return {
    name: 'flex-gap-fallback',
    enforce: 'post',
    apply: 'build',
    generateBundle(_, bundle) {
      for (const file of Object.values(bundle)) {
        if (file.type === 'asset' && file.fileName.endsWith('.css') && typeof file.source === 'string')
          file.source = withFlexGapFallback(file.source);
      }
    },
  };
}

export default defineConfig({
  base: './',
  // A folder with no .env files in it, so none are read for a release.
  envDir: release ? fileURLToPath(new URL('./node_modules/.no-env/', import.meta.url)) : undefined,
  define: { __APP_VERSION__: JSON.stringify(version) },
  plugins: [react(), tizenWidget(), csp(), flexGapFallback()],
  server: { host: '127.0.0.1' },
  build: {
    outDir: 'dist',
    target: 'chrome63',
    cssTarget: 'chrome63',
    modulePreload: false,
    cssCodeSplit: false,
    assetsInlineLimit: 0,
    rolldownOptions: {
      output: {
        format: 'iife',
        entryFileNames: 'assets/app.js',
        assetFileNames: 'assets/[name][extname]',
      },
    },
  },
});
