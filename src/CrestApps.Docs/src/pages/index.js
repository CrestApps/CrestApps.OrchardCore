import clsx from 'clsx';
import Link from '@docusaurus/Link';
import Head from '@docusaurus/Head';
import useDocusaurusContext from '@docusaurus/useDocusaurusContext';
import Layout from '@theme/Layout';
import Heading from '@theme/Heading';
import ManualSearch from '@site/src/components/Manual/ManualSearch';
import Icon from '@site/src/components/SiteIcon';
import {organization} from '@site/src/data/organization';
import styles from './index.module.css';

const MANUALS = [
  {
    key: 'user',
    label: 'User Manual',
    icon: 'book-open',
    title: 'I use the app',
    description:
      'For agents, supervisors, managers and administrators who work in the browser. Step-by-step instructions, screencasts, use cases and training paths. No code.',
    to: '/docs/user-manual',
    cta: 'Open the User Manual',
    links: [
      {label: 'Find your way around', to: '/docs/user-manual/getting-started/finding-your-way'},
      {label: 'Training paths by role', to: '/docs/user-manual/getting-started/training-paths'},
      {label: 'Use cases', to: '/docs/user-manual/use-cases'},
      {label: 'Glossary', to: '/docs/user-manual/glossary'},
    ],
  },
  {
    key: 'technical',
    label: 'Technical Manual',
    icon: 'wrench',
    title: 'I install, configure or extend it',
    description:
      'For developers and IT. Packages and feature IDs, appsettings.json and environment variables, recipes, architecture, operations and extension points.',
    to: '/docs/intro',
    cta: 'Open the Technical Manual',
    links: [
      {label: 'Getting started', to: '/docs/getting-started'},
      {label: 'Configuration reference', to: '/docs/configuration'},
      {label: 'Feature IDs', to: '/docs/feature-reference'},
      {label: 'Release notes', to: '/docs/changelog'},
    ],
  },
];

const AREAS = [
  {
    title: 'AI Assistant',
    inHero: true,
    icon: 'hexagon-nodes',
    text: 'AI chat, AI profiles, website chat, knowledge from your documents, tools and agents.',
    user: '/docs/user-manual/ai',
    technical: '/docs/ai',
  },
  {
    title: 'CRM',
    inHero: true,
    icon: 'contact',
    text: 'Contacts, leads, accounts and opportunities, subjects, dispositions and campaigns.',
    user: '/docs/user-manual/crm',
    technical: '/docs/omnichannel',
  },
  {
    title: 'Contact Center',
    inHero: true,
    icon: 'headset',
    text: 'Queues, entry points and IVR menus, the dialer, the agent workspace and the live dashboard.',
    user: '/docs/user-manual/agent-workspace',
    technical: '/docs/contact-center',
  },
  {
    title: 'Messaging',
    inHero: true,
    icon: 'messages-square',
    text: 'A shared inbox for text conversations, templates, broadcasts and automatic follow-ups.',
    user: '/docs/user-manual/messaging',
    technical: '/docs/omnichannel/messaging-workspace',
  },
  {
    title: 'Phone',
    inHero: true,
    icon: 'phone',
    text: 'The soft phone, the browser extension and Windows app, extensions and voicemail.',
    user: '/docs/user-manual/phone',
    technical: '/docs/telephony',
  },
  {
    title: 'Service Desk',
    inHero: true,
    icon: 'life-buoy',
    text: 'Tickets for customers and employees, desks, service levels, boards, a customer portal and a knowledge base.',
    user: '/docs/user-manual/service-desk',
    technical: '/docs/modules/tickets',
  },
  {
    title: 'Knowledge Base',
    inHero: true,
    icon: 'book-a',
    text: 'A help center at /help: articles in categories, who can read each one, search, related articles and what readers found helpful.',
    user: '/docs/user-manual/knowledge-base',
    technical: '/docs/modules/knowledge-base',
  },
  {
    title: 'Workforce',
    inHero: true,
    icon: 'users',
    text: 'Workers and teams, shift planning, time off, time clock and time tracking, labor rules and a My Work portal.',
    user: '/docs/user-manual/workforce',
    technical: '/docs/modules/workforce',
  },
  {
    title: 'Field Service',
    inHero: true,
    icon: 'wrench',
    text: 'Work orders, assets and dispatch for the technicians you send to a customer site.',
    user: '/docs/user-manual/field-service',
    technical: '/docs/modules/field-service',
  },
  {
    title: 'Commerce',
    inHero: true,
    icon: 'shopping-cart',
    text: 'Products, carts, checkout, payments, shipping, inventory, orders and returns, markets and a headless API.',
    user: '/docs/user-manual/commerce',
    technical: '/docs/modules/commerce',
  },
  {
    title: 'Calendars and Scheduling',
    inHero: true,
    icon: 'calendar-days',
    text: 'Shared calendars and bookable scheduling for people, rooms and resources.',
    user: '/docs/user-manual/calendars',
    technical: '/docs/modules/calendars-and-scheduling',
  },
  {
    title: 'Finance and Payroll',
    inHero: true,
    icon: 'banknote',
    text: 'Bank accounts and checks, employers, pay runs with approval, direct deposit, income tax, garnishments, filings and My Pay.',
    user: '/docs/user-manual/finance',
    technical: '/docs/modules/finance-and-payroll',
  },
  {
    title: 'Invoicing & Billing',
    inHero: true,
    icon: 'file-invoice-dollar',
    text: 'Invoices, estimates and credit notes, payment terms, reminders and late fees, recurring billing, subscriptions and installment plans.',
    user: '/docs/user-manual/invoicing-and-billing',
    technical: '/docs/invoicing-and-billing',
  },
  {
    title: 'Learning (LMS)',
    inHero: true,
    icon: 'graduation-cap',
    text: 'Courses, quizzes, certifications and learning paths, SCORM, xAPI and LTI content, digital credentials and a Moodle import.',
    user: '/docs/user-manual/learning',
    technical: '/docs/modules/learning',
  },
  {
    title: 'Surveys',
    inHero: true,
    icon: 'clipboard-list',
    text: 'Surveys, polls, forms and quizzes with logic, versions, scoring, reports and workflows.',
    user: '/docs/user-manual/surveys',
    technical: '/docs/modules/surveys',
  },
  {
    title: 'Mailing Lists',
    inHero: true,
    icon: 'mail',
    text: 'Mailing lists people sign up to, double opt-in, a sign-up form, welcome offers and a record of each person\'s consent.',
    user: '/docs/user-manual/mailing-lists',
    technical: '/docs/modules/mailing-lists',
  },
  {
    title: 'Advanced SEO',
    inHero: true,
    icon: 'search-check',
    text: 'Structured data, llms.txt, rules for AI crawlers, page scores, the SEO Expert and IndexNow.',
    user: '/docs/user-manual/administration/advanced-seo',
    technical: '/docs/modules/advanced-seo',
  },
  {
    title: 'Reports and Report Builder',
    inHero: true,
    icon: 'chart-column',
    text: 'Ready-made reports, and a drag-and-drop builder for your own reports, charts and dashboards.',
    user: '/docs/user-manual/reports',
    technical: '/docs/modules/report-builder',
  },
  {
    title: 'Site Administration',
    icon: 'shield-check',
    text: 'Users and roles, import and export, Do Not Call lists, phone number checks and time zones.',
    user: '/docs/user-manual/site-administration',
    technical: '/docs/modules',
  },
];

/** What the site and the modules are, in the schema.org vocabulary that search engines and AI assistants read. */
function HomepageStructuredData() {
  const {siteConfig} = useDocusaurusContext();
  const url = `${siteConfig.url}/`;
  const data = {
    '@context': 'https://schema.org',
    '@graph': [
      {'@type': 'WebSite', name: siteConfig.title, url, inLanguage: 'en', publisher: organization},
      {
        '@type': 'SoftwareApplication',
        name: siteConfig.title,
        description: 'Open-source modules that turn an Orchard Core CMS site into a business application.',
        applicationCategory: 'BusinessApplication',
        operatingSystem: 'Windows, Linux, macOS',
        license: 'https://opensource.org/license/mit',
        offers: {'@type': 'Offer', price: 0, priceCurrency: 'USD'},
        featureList: AREAS.map((area) => `${area.title}: ${area.text}`),
        url,
        sameAs: ['https://github.com/CrestApps/CrestApps.OrchardCore'],
        author: organization,
      },
    ],
  };

  return (
    <Head>
      <script type="application/ld+json">{JSON.stringify(data)}</script>
    </Head>
  );
}

function HomepageHeader() {
  const {siteConfig} = useDocusaurusContext();
  return (
    <header className={clsx('hero hero--primary', styles.heroBanner)}>
      <div className="container">
        <Heading as="h1" className="hero__title">
          {siteConfig.title}
        </Heading>
        <p className={clsx('hero__subtitle', styles.heroDefinition)}>
          CrestApps Orchard Core is a set of open-source modules that turn an Orchard Core CMS site into a business
          application, all managed from the site's admin.
        </p>
        <ul className={styles.heroFacts}>
          {AREAS.filter((area) => area.inHero).map((area) => (
            <li key={area.title}>
              <Link to={area.user}>
                <Icon name={area.icon} />
                {area.title}
              </Link>
            </li>
          ))}
        </ul>
        <a className={styles.heroJump} href="#product-areas">
          Browse by product area
        </a>
      </div>
    </header>
  );
}

function ManualCard({manual}) {
  return (
    <div className={clsx('col col--6', styles.cardColumn)}>
      <section className={clsx(styles.card, styles[`card_${manual.key}`])} aria-labelledby={`manual-${manual.key}`}>
        <div className={styles.cardHeader}>
          <span className={clsx(styles.cardIcon, styles[`cardIcon_${manual.key}`])}>
            <Icon name={manual.icon} />
          </span>
          <span className={clsx(styles.badge, styles[`badge_${manual.key}`])}>{manual.label}</span>
        </div>
        <Heading as="h3" id={`manual-${manual.key}`} className={styles.cardTitle}>
          {manual.title}
        </Heading>
        <p className={styles.cardText}>{manual.description}</p>
        {manual.key === 'user' && <ManualSearch placeholder='e.g. "transfer a call" or "create a queue"' />}
        <ul className={styles.cardLinks}>
          {manual.links.map((link) => (
            <li key={link.to}>
              <Link to={link.to}>{link.label}</Link>
            </li>
          ))}
        </ul>
        <Link className={clsx('button button--lg', styles[`cardButton_${manual.key}`])} to={manual.to}>
          {manual.cta}
        </Link>
      </section>
    </div>
  );
}

function ProductAreas() {
  return (
    <section className={styles.areas}>
      <div className="container">
        <Heading as="h2" id="product-areas" className={styles.areasTitle}>
          Browse by product area
        </Heading>
        <div className="row">
          {AREAS.map((area) => (
            <div key={area.title} className={clsx('col col--4', styles.areaColumn)}>
              <div className={styles.area}>
                <Heading as="h3" className={styles.areaTitle}>
                  <span className={styles.areaIcon}>
                    <Icon name={area.icon} />
                  </span>
                  {area.title}
                </Heading>
                <p>{area.text}</p>
                <div className={styles.areaLinks}>
                  <Link className={styles.userLink} to={area.user}>
                    How to use it
                  </Link>
                  <Link className={styles.technicalLink} to={area.technical}>
                    How it works
                  </Link>
                </div>
              </div>
            </div>
          ))}
        </div>
      </div>
    </section>
  );
}

export default function Home() {
  return (
    <Layout
      title="Documentation: AI, CRM, Contact Center and more"
      description="User and Technical Manuals for CrestApps, the open-source Orchard Core modules for AI, CRM, contact center, commerce, service desk, payroll and more.">
      <HomepageStructuredData />
      <HomepageHeader />
      <main>
        <div className={clsx('container', styles.cards)}>
          <Heading as="h2" className={styles.cardsTitle}>
            Two manuals for two kinds of reader. Pick the one that fits you.
          </Heading>
          <div className="row">
            {MANUALS.map((manual) => (
              <ManualCard key={manual.key} manual={manual} />
            ))}
          </div>
        </div>
        <ProductAreas />
      </main>
    </Layout>
  );
}
