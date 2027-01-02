---
sidebar_label: Custom LLM (WebSocket)
sidebar_position: 6
title: Custom LLM over a WebSocket
description: Answer AI turns from your own server over a WebSocket, for a model or agent that does not speak an OpenAI-compatible API.
---

| | |
| --- | --- |
| **Feature Name** | Custom LLM (WebSocket) |
| **Feature ID** | `CrestApps.OrchardCore.AI.CustomLlm` |

Use this provider when the model or agent that should answer runs on your own server and does not expose an OpenAI-compatible API. Each turn is sent to your server over a WebSocket, and its reply is streamed back to the chat, the text conversation or the phone call. If your server does speak the OpenAI API, use the OpenAI provider with its address instead.

## Set it up

1. Enable **Custom LLM (WebSocket)**.
2. Add a **Custom LLM (WebSocket)** connection with **ClientName** `CustomLlm` in the site's configuration (the same `CrestApps:AI:Connections` section the [Ollama](ollama.md#configuration) page shows). Its **Endpoint** is your server's address (`wss://`, or `https://`, which is used as `wss://`), and its **API key**, when set, is sent as `Authorization: Bearer` when the socket opens. Under **Artificial intelligence** → **Provider connections**, **Add connection** also offers **Custom LLM (WebSocket)**, but that form only has a **Title** and a **Technical name**: it does not take an address or a key. A [recipe](#recipe-setup) can add a connection with its address.
3. Add a deployment on that connection. Its model name is sent with each request, so one server can host several agents.
4. Choose the deployment as the chat deployment of an AI profile.


<YouTube video="ai-providers-other" title="Video of adding a Custom LLM (WebSocket) connection" start={196} end={228} />

## Recipe setup

Use `AIProviderConnections` to create the connection and `AIDeployment` to create the deployment that profiles can select. The address goes under `Properties`, in `Endpoint`.

```json
{
  "steps": [
    {
      "name": "AIProviderConnections",
      "Connections": [
        {
          "Source": "CustomLlm",
          "Name": "collections",
          "DisplayText": "Collections agent server",
          "Properties": {
            "Endpoint": "wss://llm.example.com/agent"
          }
        }
      ]
    },
    {
      "name": "AIDeployment",
      "Deployments": [
        {
          "Name": "collections-agent",
          "ModelName": "collections-agent",
          "ClientName": "CustomLlm",
          "ConnectionName": "collections",
          "Properties": {
            "AIDeploymentMetadata": {
              "Features": [ "textGeneration", "streaming" ]
            }
          }
        }
      ]
    }
  ]
}
```

If your server checks an API key, give it in `ApiKey`, next to `Endpoint`. The site stores it encrypted, as it stores the keys of the other providers, and a deployment plan leaves it out. A site that already has the connection keeps its own key when it imports the plan, while the server stays the same. For a site that doesn't have it yet, put the key in the recipe.

The recipe checks a `wss://` address as it checks an `https://` one, and a `ws://` address as it checks an `http://` one: the host name must resolve, and it can't be on [the site's own network](#a-server-on-your-own-network).

Three rules hold when a recipe updates a connection the site already has:

- An API key stays with its server. A recipe that moves the connection to another host or port, or between `wss://` and `ws://`, leaves it without the stored API key. `https://` counts as `wss://` here, and `http://` as `ws://`.
- A connection that is defined in the site's configuration is changed there only. A recipe that names it leaves it as it is and writes a warning to the log.
- A connection is imported as a whole or not at all. When the recipe has a value that can't be read, such as a number in the place of text, the import reports it, the stored connection stays as it was, and the log names the connection.

## A server on your own network

The address is checked each time a socket opens, for a connection in the site's configuration too, as it is for the other model providers. If your server runs on this machine or on a private network, the host allows that in the configuration:

```json
{
  "OrchardCore": {
    "CrestApps": {
      "AI": {
        "Egress": {
          "AllowPrivateNetwork": true
        }
      }
    }
  }
}
```

In the Development environment a server on this machine needs no setting. The connection goes to the server directly. A host whose only way out is a proxy sets `CrestApps:Egress:UseSystemProxy` to `true`.

## The protocol

For each turn, the site opens a socket, sends one `request` message, and reads messages until `done` or `error`. Every message is a JSON text frame.

```json
{"type":"request","model":"collections-agent","conversationId":"4d2dz2gjsyhd22s2xanjna934k","messages":[{"role":"system","content":"You are..."},{"role":"user","content":"Can I pay next week?"}],"temperature":0.3,"maxOutputTokens":400}
```

Your server answers with any number of `delta` messages, then `done`:

```json
{"type":"delta","content":"Yes, "}
{"type":"delta","content":"I can set that up for you."}
{"type":"done","usage":{"inputTokens":812,"outputTokens":11}}
```

`usage` is optional; when given, it is counted in AI usage. Send `{"type":"error","message":"..."}` to fail the turn. If nothing arrives for 30 seconds, the turn fails. `messages` holds the whole conversation so far, including the system message with the profile's instructions; `role` is `system`, `user` or `assistant`. `conversationId` is the AI session, so your server can keep its own state per conversation.

The provider answers chat turns only: tools the profile has are not sent to your server, and embeddings, images and speech come from other providers.
