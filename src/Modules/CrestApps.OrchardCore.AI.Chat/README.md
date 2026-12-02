# Artificial Intelligence

Provides UI to interact with AI models using the profiles.

## Features

| Feature | Id | Description |
| --- | --- | --- |
| AI Chat | `CrestApps.OrchardCore.AI.Chat` | Provides UI to interact with AI models using the profiles. |
| AI Chat Admin Widget | `CrestApps.OrchardCore.AI.Chat.AdminWidget` | Provides a floating AI chat widget on every admin page, allowing users to interact with a predefined AI profile. |
| AI Chat Session Analytics | `CrestApps.OrchardCore.AI.Chat.Analytics` | Tracks chat session usage metrics (unique visitors, handle time, containment rate, abandonment rate) and reports them, with the extracted data and conversion goals, under Reports. |
| AI Usage Analytics | `CrestApps.OrchardCore.AI.UsageAnalytics` | Records the usage of every request sent to an AI provider (tokens, audio, images and automated voice call summaries) and provides the AI Usage Analytics report. |

Enable a feature under **Configuration > Features**, or with the `Feature` step of a recipe.

## Dependencies

Enabling a feature of this module enables the features it depends on:

- `OrchardCore.Liquid`
- [`CrestApps.OrchardCore.Resources`](../CrestApps.OrchardCore.Resources/README.md)
- `CrestApps.OrchardCore.AI.Chat.Core`
- `OrchardCore.SignalR`
- [`CrestApps.OrchardCore.AI`](../CrestApps.OrchardCore.AI/README.md)
- [`CrestApps.OrchardCore.AI.Agent`](../CrestApps.OrchardCore.AI.Agent/README.md)

## Extension points

- `IAIChatHubClient` (CrestApps.OrchardCore.AI.Chat.Core): OrchardCore-specific extension of the framework `IAIChatHubClient`.
- `IChatHubClient` (CrestApps.OrchardCore.AI.Chat.Core): Defines the common SignalR client methods shared by both AI Chat and Chat Interaction hubs.

## Visitor address

- The anonymous visitor's address, used by the chat rate limits, is taken from the connection, not from a client's `X-Forwarded-For` header. Behind a proxy, enable Orchard Core's Reverse Proxy feature so the connection carries the client's address.

## Images in chat output

Model output is rendered as Markdown, so a poisoned page or document can have the model write an image whose URL carries the conversation out of the page. Two layers stop it:

- **The renderer.** The chat scripts' sanitizer (from CrestApps.Core) drops audio, video, SVG, MathML, `<style>`, the `background`, `poster` and `srcset` attributes, any input but a disabled task-list checkbox, and every style property but a short list of layout ones. It shows an image only from the site itself, a `data:image` URL or a host the chat configuration names in `allowedImageHosts`; any other image is shown as a link. The module fills `allowedImageHosts` with the hosts of `CrestApps_AI:Chat:ContentSecurityPolicy:ImageSources` and of the tenant's media CDN (`OrchardCore_Media:CdnBaseUrl`), on the chat page, the admin widget, the chat widget, the profile test page and Chat Interactions.
- **The browser (opt in).** With `CrestApps_AI:Chat:ContentSecurityPolicy:Enabled: true`, a page that renders chat sends `Content-Security-Policy: img-src 'self' data: blob: <sources>; media-src 'self' data: blob: <sources>`, added beside any policy the site already sends. It is sent when a chat shape (`AIChatSessionChat`, `AIChatAdminWidget`, `ChatInteractionChat`, or the `AIChat` widget's item) is displayed, from an `IShapeDisplayEvents` handler, so a widget whose shape is cached still sends it; another module that renders chat adds its shape types to `ChatImageContentSecurityPolicyShapeOptions`. It is off by default because it covers the whole page: it also blocks map tiles (the Dispatch, Geo and Classifieds maps) and external avatars on any page that carries a chat widget. The tenant's media CDN is allowed automatically; list the other hosts a site needs, such as `https://tile.openstreetmap.org`, under `ImageSources`.

**Generated images.** By default the `generate_image` tool is CrestApps.Core's: the answer carries the provider's image address, which the renderer shows as a link (and the opt-in policy blocks) unless its host is listed under `ImageSources`, and which usually expires within hours. A host can instead keep generated images in the tenant's media, with Orchard Core Media on and `CrestApps_AI:GeneratedImages:StoreInMedia: true` (a tenant restart applies it). The tool then asks the image model for the bytes and stores them under `ai-generated-images/{year}/{month}/` with a random file name, so the answer shows the image from the site or its media CDN, which both the renderer and the policy allow without listing anything. Media files are public to anyone with the address, so this publishes the images of every conversation, private ones included, until they expire. The limits that come with it:

- `MaxImageBytes` (10 MB by default): a larger image is not kept.
- The `ai-generated-images` attempt policy: 20 images an hour per signed-in user, or per network for an anonymous visitor; work with no request (a workflow or a background chat) is counted per chat session, interaction or profile, and shares one count only when nothing identifies it. On top of it, the `ai-generated-images-tenant` policy caps the whole tenant at 200 images an hour, whoever asks (`CrestApps_Throttling:AttemptPolicies:ai-generated-images-tenant`). A refused call doesn't reach the model. Change it under `CrestApps_Throttling:AttemptPolicies:ai-generated-images`.
- `RetentionDays` (30 by default): the daily **AI Generated Image Retention** background task deletes kept images older than that, then the month and year folders it left empty (never the current month's or year's); 0 keeps them.

## Documentation

See [AI Chat](../../CrestApps.Docs/docs/ai/chat.md) in the technical manual.
