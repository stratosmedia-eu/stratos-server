# Podcast discovery

`POST /api/v1/podcasts/discovery/search` accepts `{ "query": "history", "limit": 20 }` for an authenticated viewer while the Podcasts plugin is enabled. Limit is 1–100; query is 1–200 characters without controls. Results contain `provider` (`apple-podcasts`) and `items` with title, feedUrl, optional author and directoryUrl. Results do not subscribe or fetch feeds or artwork. OPML import/export remains the existing codec.

Discovery is off by default. Server configuration `Plugins:podcasts:Discovery:Enabled` enables Apple's public iTunes Search API. Search text and the server IP leave the server; the outside-services inventory names the directory and hostname. No API key or new admin route is introduced. Returned feed URLs are untrusted discovery data; callers must use the existing guarded feed-add flow rather than fetch them directly.

Requests use the outbound guard, public addresses only, and HTTPS itunes.apple.com:443 on every redirect hop. Responses are bounded to 1 MiB and requests to ten seconds. A server-wide three-second interval limits uncached requests to twenty per minute. Successful results stay in a bounded memory cache for ten minutes. Named-client HTTP request logging is disabled to keep searches out of administrator logs. Provider errors return stable problem codes; query strings and provider response bodies are not included in these errors.

Official API contract: https://developer.apple.com/library/archive/documentation/AudioVideo/Conceptual/iTuneSearchAPI/Searching.html
No live directory call or subscription was made during implementation; tests use a local fake service behind an injected test handler.
