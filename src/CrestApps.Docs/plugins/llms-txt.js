// Publishes the latest docs for AI assistants and answer engines, as the llms.txt proposal (https://llmstxt.org)
// describes:
//
// - /llms.txt lists every page with its description, in the order and groups of the menus;
// - /llms-user-manual.txt, /llms-technical-manual.txt and /llms-videos.txt hold the whole text of one menu's pages;
// - every page has a Markdown version at its own address plus ".md", which the page names in its <head>
//   (see src/theme/DocItem/Metadata).
//
// The files are written by `npm run build`; `npm start` does not serve them.

import {mkdir, readFile, writeFile} from 'node:fs/promises';
import {dirname, join, posix} from 'node:path';
import videos from '../src/data/videos.json' with {type: 'json'};

const MANUALS = [
    {key: 'user-manual', title: 'User Manual', sidebar: 'userManualSidebar', about: 'For people who use the app in the browser.'},
    {key: 'technical-manual', title: 'Technical Manual', sidebar: 'technicalSidebar', about: 'For developers and IT.'},
    {key: 'videos', title: 'Videos', sidebar: 'videosSidebar', about: 'The chapters and transcript of each video.'},
];

const trimSlash = (path) => path.replace(/\/+$/, '');

/** The address of a page's Markdown version. */
const markdownPath = (permalink) => `${trimSlash(permalink)}.md`;

/** A page's text as plain Markdown: no front matter, imports or React components, and links that work anywhere. */
function toMarkdown(source, doc, permalinks, siteUrl) {
    const docsFolder = posix.dirname(doc.source.replace('@site/', ''));

    const resolve = (target) => {
        const [path, anchor] = target.split('#');

        if (/\.mdx?$/.test(path)) {
            const permalink = permalinks.get(posix.normalize(posix.join(docsFolder, path)));

            if (permalink) {
                return `${siteUrl}${markdownPath(permalink)}${anchor ? `#${anchor}` : ''}`;
            }
        }

        return target.startsWith('/') ? `${siteUrl}${target}` : target;
    };

    return source
        .replace(/\r\n/g, '\n')
        .replace(/^---\n[\s\S]*?\n---\n/, '')
        .replace(/^import .*\n/gm, '')
        .replace(/\{\/\*[\s\S]*?\*\/\}/g, '')
        .replace(/<YouTube\b([^>]*?)\/>/g, (_, attributes) => {
            const read = (name) => new RegExp(`\\b${name}="([^"]*)"`).exec(attributes)?.[1];
            const id = read('id') ?? videos[read('video')];

            return id ? `Video: [${read('title') ?? 'Watch on YouTube'}](https://youtu.be/${id})` : '';
        })
        .replace(/<AskYourAdmin\s*\/>/g, "If something on this page is missing, ask your administrator.")
        .replace(/<\/?(AskYourAdmin|ManualSearch)\b[^>]*>/g, '')
        .replace(/^:::\w+(?:\[([^\]]*)\])?.*$/gm, (_, title) => (title ? `**${title}**` : ''))
        .replace(/^:::\s*$/gm, '')
        .replace(/\]\(([^)\s]+)\)/g, (_, target) => `](${resolve(target)})`)
        .replace(/\n{3,}/g, '\n\n')
        .trim();
}

export default function llmsTxtPlugin() {
    let version;

    return {
        name: 'crestapps-llms-txt',

        async allContentLoaded({allContent}) {
            const content = allContent['docusaurus-plugin-content-docs']?.default;

            version = content?.loadedVersions.find((v) => v.versionName === 'current');
        },

        async postBuild({siteDir, outDir, siteConfig}) {
            if (!version) {
                throw new Error('llms.txt: the current docs version was not found.');
            }

            const siteUrl = trimSlash(siteConfig.url);
            const docs = new Map(version.docs.map((doc) => [doc.id, doc]));
            const permalinks = new Map(version.docs.map((doc) => [doc.source.replace('@site/', ''), doc.permalink]));
            const texts = new Map();

            for (const doc of version.docs) {
                const source = await readFile(join(siteDir, doc.source.replace('@site/', '')), 'utf8');
                const body = toMarkdown(source, doc, permalinks, siteUrl);
                // The description goes under the page's own heading, when it has one.
                const own = body.startsWith('# ') ? body.split('\n')[0] : null;
                const markdown = [own ?? `# ${doc.title}`, doc.description && `> ${doc.description}`, own ? body.slice(own.length).trim() : body]
                    .filter(Boolean)
                    .join('\n\n')
                    .concat('\n');
                const file = join(outDir, markdownPath(doc.permalink).slice(siteConfig.baseUrl.length));

                texts.set(doc.id, markdown);
                await mkdir(dirname(file), {recursive: true});
                await writeFile(file, markdown);
            }

            const link = (id) => {
                const doc = docs.get(id);

                return `- [${doc.title}](${siteUrl}${markdownPath(doc.permalink)})${doc.description ? `: ${doc.description}` : ''}`;
            };

            // Walks a menu in order, giving each category its own heading.
            const walk = (items, trail, sections) => {
                for (const item of items) {
                    if (item.type === 'doc' || item.type === 'ref') {
                        sections.at(-1).ids.push(item.id);
                    } else if (item.type === 'category') {
                        const section = {title: [...trail, item.label].join(' > '), ids: []};

                        sections.push(section);

                        if (item.link?.type === 'doc') {
                            section.ids.push(item.link.id);
                        }

                        walk(item.items, [...trail, item.label], sections);
                        sections.push({title: trail.join(' > '), ids: []});
                    }
                }
            };

            const index = [
                `# ${siteConfig.title}`,
                '',
                '> CrestApps Orchard Core is a set of open-source (MIT) modules that turn an Orchard Core CMS site into a business application: an AI assistant, CRM, contact center, messaging, phone, service desk, knowledge base, workforce, field service, commerce, scheduling, payroll, invoicing, learning, surveys, mailing lists, SEO and reports.',
                '',
                'Every page below is a Markdown file. The latest version is documented; older versions are not listed.',
                '',
                ...MANUALS.map((manual) => `- [The whole ${manual.title} in one file](${siteUrl}${siteConfig.baseUrl}llms-${manual.key}.txt): ${manual.about}`),
            ];

            const menuPages = new Set();

            for (const manual of MANUALS) {
                const sections = [{title: '', ids: []}];

                walk(version.sidebars[manual.sidebar], [], sections);

                const listed = sections.filter((section) => section.ids.length > 0);

                for (const section of listed) {
                    index.push('', `## ${manual.title}${section.title ? `: ${section.title}` : ''}`, '', ...section.ids.map(link));
                    section.ids.forEach((id) => menuPages.add(id));
                }

                const full = listed.flatMap((section) => section.ids).map((id) => texts.get(id));

                await writeFile(join(outDir, `llms-${manual.key}.txt`), `# ${siteConfig.title}: ${manual.title}\n\n${full.join('\n---\n\n')}`);
            }

            // Pages that only the footer or another page links to, such as the glossary.
            const others = version.docs.filter((doc) => !menuPages.has(doc.id)).map((doc) => link(doc.id));

            if (others.length > 0) {
                index.push('', '## Other pages', '', ...others);
            }

            await writeFile(join(outDir, 'llms.txt'), `${index.join('\n')}\n`);
        },
    };
}
