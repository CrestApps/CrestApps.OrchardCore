import React from 'react';
import clsx from 'clsx';
import Link from '@docusaurus/Link';
import Head from '@docusaurus/Head';
import {useLocation} from '@docusaurus/router';
import Home from '@theme-original/DocBreadcrumbs/Items/Home';
import Icon from '@site/src/components/SiteIcon';
import {manualOfPath, useManualHomePath} from '@site/src/components/Manual/manuals';
import styles from './styles.module.css';

/**
 * Adds the manual the page belongs to right after the home crumb, so the trail reads
 * Home > User Manual > Section > Page (or Home > Technical Manual > ...).
 * Category pages have no doc, so the manual comes from the address.
 */
export default function HomeWrapper(props) {
  const {pathname} = useLocation();
  const manual = manualOfPath(pathname);
  const manualPath = useManualHomePath(manual);

  return (
    <>
      <Head>
        <html data-manual={manual.key} />
      </Head>
      <Home {...props} />
      <li className={clsx('breadcrumbs__item', styles.manualItem, styles[`manualItem_${manual.key}`])}>
        <Link className="breadcrumbs__link" to={manualPath}>
          <Icon name={manual.icon} className={styles.manualIcon} />
          {manual.label}
        </Link>
      </li>
    </>
  );
}
