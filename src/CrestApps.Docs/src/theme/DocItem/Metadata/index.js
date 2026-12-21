import React from 'react';
import Head from '@docusaurus/Head';
import useDocusaurusContext from '@docusaurus/useDocusaurusContext';
import {PageMetadata} from '@docusaurus/theme-common';
import {useDoc, useDocsVersion} from '@docusaurus/plugin-content-docs/client';
import Metadata from '@theme-original/DocItem/Metadata';
import {manualOfDoc} from '@site/src/components/Manual/manuals';
import {organization} from '@site/src/data/organization';

/**
 * Adds what search engines and AI assistants read about a page:
 *
 * - a title that names the manual, since both manuals have pages such as "Accounts";
 * - the address of the page's Markdown version, written by plugins/llms-txt.js;
 * - a schema.org TechArticle.
 *
 * Older versions are not indexed (see docusaurus.config.js), so they get none of it.
 */
export default function MetadataWrapper(props) {
  const {metadata, frontMatter} = useDoc();
  const {version, isLast} = useDocsVersion();
  const {siteConfig} = useDocusaurusContext();

  if (!isLast || version !== 'current') {
    return <Metadata {...props} />;
  }

  const manual = manualOfDoc(metadata.id);
  // The manuals' first pages are already named after the manual, and a video page says it is a video.
  const namesItself = metadata.id === manual.homeDocId || metadata.id.startsWith('user-manual/videos/');
  const path = metadata.permalink.replace(/\/+$/, '');
  const url = `${siteConfig.url}${path}/`;

  const article = {
    '@context': 'https://schema.org',
    '@type': 'TechArticle',
    headline: metadata.title,
    description: metadata.description,
    url,
    mainEntityOfPage: url,
    inLanguage: 'en',
    ...(metadata.lastUpdatedAt ? {dateModified: new Date(metadata.lastUpdatedAt).toISOString()} : {}),
    ...(frontMatter.image ? {image: `${siteConfig.url}${frontMatter.image}`} : {}),
    audience: {
      '@type': 'Audience',
      audienceType: manual.key === 'user' ? 'Users and administrators' : 'Developers and IT',
    },
    isPartOf: {'@type': 'WebSite', name: siteConfig.title, url: `${siteConfig.url}/`},
    author: organization,
    publisher: organization,
  };

  return (
    <>
      <Metadata {...props} />
      {!namesItself && <PageMetadata title={`${metadata.title} (${manual.label})`} />}
      <Head>
        <link rel="alternate" type="text/markdown" href={`${siteConfig.url}${path}.md`} />
        <script type="application/ld+json">{JSON.stringify(article)}</script>
      </Head>
    </>
  );
}
