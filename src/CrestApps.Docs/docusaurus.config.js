// @ts-check

import {themes as prismThemes} from 'prism-react-renderer';
import releasedVersions from './versions.json' with {type: 'json'};

// Released versions stay readable but out of search results, so they do not compete with the latest pages.
const olderVersions = Object.fromEntries(
  releasedVersions.map((version) => [version, {label: version, path: version, noIndex: true}]),
);

/** @type {import('@docusaurus/types').Config} */
const config = {
  title: 'CrestApps Orchard Core',
  tagline: 'User Manual and Technical Manual for the CrestApps Orchard Core modules',
  favicon: 'img/favicon.ico',
  titleDelimiter: '|',

  future: {
    v4: true,
  },

  url: 'https://orchardcore.crestapps.com',
  baseUrl: '/',
  // GitHub Pages serves a page at its address with a slash and redirects the one without, so links, canonical
  // addresses and the sitemap all use the slash.
  trailingSlash: true,

  organizationName: 'CrestApps',
  projectName: 'CrestApps.OrchardCore',

  // The User Manual and the Technical Manual link to each other everywhere, so a broken link or anchor fails the build.
  onBrokenLinks: 'throw',
  onBrokenAnchors: 'throw',

  markdown: {
    hooks: {
      onBrokenMarkdownLinks: 'throw',
    },
  },

  i18n: {
    defaultLocale: 'en',
    locales: ['en'],
  },

  themes: [
    [
      '@easyops-cn/docusaurus-search-local',
      /** @type {import("@easyops-cn/docusaurus-search-local").PluginOptions} */
      ({
        hashed: true,
        language: ['en'],
        highlightSearchTermsOnTargetPage: true,
        explicitSearchResultPath: true,
        // Each manual gets its own search index, so a reader can search both (the default) or only one:
        // the search box and the search page have a User Manual and a Technical Manual checkbox. The
        // Technical Manual is every doc except the User Manual; `exclude` is added by our patch
        // (patches/@easyops-cn+docusaurus-search-local+*.patch). The User Manual comes first: a page
        // belongs to the first context whose path it is under.
        searchContextByPaths: [
          {
            label: 'User Manual',
            path: 'docs/user-manual',
          },
          {
            label: 'Technical Manual',
            path: 'docs',
            exclude: ['docs/user-manual'],
          },
        ],
        useAllContextsWithNoSearchContext: true,
      }),
    ],
  ],

  // Keeps the menu scrolled to the page being read.
  clientModules: ['./src/clientModules/scrollMenuToCurrentPage.js'],

  plugins: [
    './plugins/llms-txt.js',
    [
      '@docusaurus/plugin-client-redirects',
      /** @type {import('@docusaurus/plugin-client-redirects').Options} */
      ({
        redirects: [
          {
            // The single-page agent and supervisor manual became the task-by-task User Manual.
            from: '/docs/contact-center/user-manual',
            to: '/docs/user-manual',
          },
          {
            // The Tickets and Knowledge Base pages became the Service Desk section of the User Manual.
            from: '/docs/user-manual/administration/tickets',
            to: '/docs/user-manual/service-desk',
          },
          {
            // The Knowledge Base, once a page of the Service Desk section, has a section of its own.
            from: ['/docs/user-manual/administration/knowledge-base', '/docs/user-manual/service-desk/knowledge-base'],
            to: '/docs/user-manual/knowledge-base',
          },
        ],
      }),
    ],
  ],

  presets: [
    [
      'classic',
      /** @type {import('@docusaurus/preset-classic').Options} */
      ({
        docs: {
          sidebarPath: './sidebars.js',
          editUrl:
            'https://github.com/CrestApps/CrestApps.OrchardCore/tree/main/src/CrestApps.Docs/',
          lastVersion: 'current',
          // Also dates the sitemap and the pages' structured data.
          showLastUpdateTime: true,
          versions: {
            current: {
              label: 'Latest',
              path: '',
            },
            ...olderVersions,
          },
        },
        blog: false,
        sitemap: {
          lastmod: 'date',
          changefreq: null,
          priority: null,
          ignorePatterns: ['/search/**'],
        },
        theme: {
          customCss: './src/css/custom.css',
        },
      }),
    ],
  ],

  themeConfig:
    /** @type {import('@docusaurus/preset-classic').ThemeConfig} */
    ({
      image: 'img/social-card.jpg',
      metadata: [
        {property: 'og:type', content: 'website'},
        {property: 'og:site_name', content: 'CrestApps Orchard Core'},
        {property: 'og:image:width', content: '1200'},
        {property: 'og:image:height', content: '630'},
      ],
      colorMode: {
        defaultMode: 'light',
        respectPrefersColorScheme: true,
      },
      navbar: {
        title: 'CrestApps Orchard Core',
        logo: {
          alt: 'CrestApps Logo',
          src: 'img/logo.svg',
        },
        items: [
          {
            type: 'docSidebar',
            sidebarId: 'userManualSidebar',
            position: 'left',
            label: 'User Manual',
          },
          {
            type: 'docSidebar',
            sidebarId: 'technicalSidebar',
            position: 'left',
            label: 'Technical Manual',
          },
          {
            type: 'docsVersionDropdown',
            position: 'right',
            dropdownActiveClassDisabled: true,
          },
          {
            href: 'https://github.com/CrestApps/CrestApps.OrchardCore',
            label: 'GitHub',
            position: 'right',
          },
        ],
      },
      footer: {
        style: 'dark',
        links: [
          {
            title: 'User Manual',
            items: [
              {
                label: 'Start here',
                to: '/docs/user-manual',
              },
              {
                label: 'Training paths',
                to: '/docs/user-manual/getting-started/training-paths',
              },
              {
                label: 'Use cases',
                to: '/docs/user-manual/use-cases',
              },
              {
                label: 'Videos',
                to: '/docs/user-manual/videos',
              },
              {
                label: 'Glossary',
                to: '/docs/user-manual/glossary',
              },
            ],
          },
          {
            title: 'Technical Manual',
            items: [
              {
                label: 'Overview',
                to: '/docs/intro',
              },
              {
                label: 'Getting Started',
                to: '/docs/getting-started',
              },
              {
                label: 'Configuration',
                to: '/docs/configuration',
              },
              {
                label: 'Feature IDs',
                to: '/docs/feature-reference',
              },
            ],
          },
          {
            title: 'Community',
            items: [
              {
                label: 'Issues',
                href: 'https://github.com/CrestApps/CrestApps.OrchardCore/issues',
              },
            ],
          },
          {
            title: 'More',
            items: [
              {
                label: 'GitHub',
                href: 'https://github.com/CrestApps/CrestApps.OrchardCore',
              },
              {
                label: 'NuGet Packages',
                href: 'https://www.nuget.org/profiles/malhayek',
              },
              {
                label: 'CrestApps',
                href: 'https://crestapps.com',
              },
            ],
          },
        ],
        copyright: `Copyright © ${new Date().getFullYear()} CrestApps.`,
      },
      prism: {
        theme: prismThemes.github,
        darkTheme: prismThemes.dracula,
        additionalLanguages: ['csharp', 'json', 'bash'],
      },
    }),
};

export default config;
