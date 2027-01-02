---
sidebar_label: Training Business
title: Training Business
description: "The setup recipe of a site that sells courses, teaches them and issues certificates, and the setup guide steps that finish it."
user_manual:
  - user-manual/learning/start-a-training-business
---

**Training Business** (`CrestApps.OrchardCore.Learning.Business`, with `Learning.Business.Abstractions`) puts [Learning](learning.md) and the commerce modules together for a company that sells training. It keeps no records: its setup recipe turns on ordinary features, and its one setup step is the logo and colors.

| Feature | Id | Depends on |
| --- | --- | --- |
| Training Business | `CrestApps.OrchardCore.Learning.Business` | Learning Commerce, Site Theme |

## The Training business setup recipe

`training-business.recipe.json` (`TrainingBusiness`) is a setup recipe. Choose it on the setup page, or name it in `OrchardCore.AutoSetup`. It:

- turns on Learning with learner pages, quizzes, learning packages (SCORM), coursework, classes, learning paths, required learning, certifications and training evaluation; the store (products, cart, checkout, orders, customers, receipts, taxes, invoices, business accounts with members, Stripe and bank transfers); follow-ups, notifications on the site and by email, and reports
- sets the admin theme and the [CrestApps Theme](theming.md)
- makes a home page that lists the courses with the **Course list** part, and a main menu with **Courses** and **My learning** (shown to people who may take courses)
- runs the recipes `LearningRoles`, `LearningCatalog` and `LearningPublicMedia` of Learning: the suggested roles, an open catalog, and course pictures that visitors can see
- adds a certificate template, and drafts of a privacy notice and the terms of sale for the owner to finish and publish.

The recipe holds no course, price or key. What only the owner knows is asked by the setup guide. A migration never makes this content: on an existing site, turn the features on and follow the guide.

## The Training site seller store recipe

`training-seller-store.recipe.json` (`TrainingSellerStore`) is for a business that sells training sites to other businesses. Run it in a new [parent tenant](tenant-hierarchy.md). It runs [Site seller store](subscriptions.md#the-site-seller-store-recipe), and then changes the three plans: a site starts from `TrainingBusiness`, and the plans limit staff, learners and published courses.

| Plan | Example price | Staff | Learners in a month | Published courses | Backups kept |
| --- | --- | --- | --- | --- | --- |
| Starter | 49 a month | 3 | 100 | 10 | 7 days |
| Standard | 99 a month | 10 | 1,000 | 50 | 14 days |
| Premium | 199 a month | 25 | 5,000 | No limit | 30 days |

The policy of the parent tenant must allow the `TrainingBusiness` setup recipe.

## Setup guide steps

The steps are `IStoreSetupStep` implementations in the module that owns what they change, so a site with only some of the features sees only those steps. [Store setup](store-setup.md#setup-steps) describes the guide.

| Order | Step | Module | Done when | Quick action |
| --- | --- | --- | --- | --- |
| 15 | `brand` | Learning Business | The site has a logo or another default color scheme | Saves the logo and the scheme |
| 51 | `first-course` | Learning | A course is published | Publishes a course from a file an `ICourseFileImporter` reads, such as a learning package, or starts an empty one as a draft |
| 52 | `course-price` | Learning Commerce | A published course has a price | Sets the price of a course |
| 53 | `course-certificate` | Learning Certifications | A path that issues certificates asks for a course | Adds the certification, its path and its certificate |
| 65 | `team-seats` (optional) | Learning Commerce | A published product grants seats | Adds a pack of seats in a course |
| 75 | `test-enrollment` | Learning | Somebody is enrolled | Enrolls the person who runs the step |

Every step checks the permission of what it changes, for the person who runs it: **Set up the store** alone doesn't let anyone publish a course or change the theme.

A learning package reports its result from the learner's browser, where someone with the skill can change it, so [certification](learning-certifications.md) doesn't count such a result unless the course item says so (`CourseItemPart.AllowSelfReported`). When the course's required items report their own result, the certificate step asks for that decision: **Give the certificate** (the default) sets it on those items, **Don't give the certificate** leaves them as they are.

## Extending

- `ICourseFileImporter` (`Learning.Abstractions`) turns an uploaded file into an unsaved course item. [Learning Packages](learning-packages.md) registers one; the first course step uses the one that is registered.
- `ICourseOfferProvider` (`Learning.Abstractions`) says that a course page offers another way in, such as a price, so the page doesn't tell visitors that only their organization can enroll them.
