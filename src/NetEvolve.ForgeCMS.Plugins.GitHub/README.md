# NetEvolve.ForgeCMS.Plugins.GitHub

Repository figures from GitHub for embedding in content: the directive `::github{repo="owner/name"}`.

```csharp
builder.AddGitHub(["example-org/example-repo"]);
```

## What it shows

One small line: the name as a link to `https://github.com/owner/name`, then, when figures are known, **Stars**, **Forks**, **Open issues and pull requests** (one number, as the API counts them) and **Language**. Digits have no separator and the texts are English in every language. Without figures only the name link is shown. No script, no external image, no embedded third-party content.

## Rules

- **Allow-list.** The host lists the repositories at registration (`AddGitHub`). At most 20 entries, each `owner/name` with letters, digits, `-`, `_` and `.` only (owner up to 39, name up to 100 characters). An invalid entry or more than 20 entries throws `ArgumentException`, so the host does not start. A directive naming something else (or an invalid name) shows only the name, never triggers a request, and reports `GitHubRepositoryNotAllowed`.
- **No request on a visitor's request.** A hosted background service fetches; the directive reads only an in-memory snapshot. Nothing is persisted; the last known figures stay until the process stops. The static export runs no service and shows the figures known at export time (none in a separate export process), or only the name link.
- **Schedule (fixed).** First fetch 10 seconds after the start, then every 6 hours. A repository that failed is retried after 1, 5 and 15 minutes, then the 6-hour rhythm resumes. Timeout 10 seconds, response limit 256 KB (larger is a failure), redirects are not followed (a redirect is a failure). A fetch that keeps failing after the retries reports `GitHubFetchFailed`; the last known figures stay.
- **Cached pages.** After a fetch that changed figures the plugin calls `ISiteCacheInvalidator.InvalidateAllAsync`; unchanged figures call nothing.

## Token

Optional. Without a token the lower rate limits of the API apply. The token is read only from the host configuration, key `ForgeCMS:GitHub:Token` (environment variable `ForgeCMS__GitHub__Token` or a secret store), never from site files or content. It is sent only in the `Authorization` header to `api.github.com` and is never logged, never part of a diagnostic, an error text or any output.

## Data flow

- **To whom:** `https://api.github.com` only (fixed in code, not configurable).
- **What is sent:** `GET /repos/{owner}/{name}` for each listed repository, a fixed `User-Agent`, and, when configured, the token in the `Authorization` header. No visitor data, no content.
- **When:** from the background service on the schedule above, never during a visitor request.
- **Content Security Policy:** the plugin adds no origin; the page contains only a link.

## Diagnostics

| Code | Meaning |
| --- | --- |
| `GitHubRepositoryNotAllowed` | A directive names a repository that is not on the allow-list. Argument `name`. |
| `GitHubFetchFailed` | The fetch of a repository kept failing. Argument `name`. |

Both entries have no file and no line. See [Diagnostics](../../docs/diagnostics.md#codes-of-plugins).

The plugin declares both codes with `AddDiagnosticTexts<GitHubDiagnosticResources>`; the English and German texts are in `GitHubDiagnosticResources.resx` and `.de.resx`, so the admin shows them in its language (see [Diagnostic texts of a plugin](../../docs/plugins.md#diagnostic-texts-of-a-plugin)).

## Source of the response shape

GitHub REST API, [Get a repository](https://docs.github.com/en/rest/repos/repos?apiVersion=2022-11-28#get-a-repository): the fields `stargazers_count`, `forks_count`, `open_issues_count` (integers) and `language` (string or null). Required headers: [Getting started with the REST API](https://docs.github.com/en/rest/using-the-rest-api/getting-started-with-the-rest-api?apiVersion=2022-11-28).
