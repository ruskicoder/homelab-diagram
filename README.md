# Homelab Diagram

Homelab Diagram draws home network diagrams in your web browser. You place devices, connect their
ports, group the devices into networks, and export the drawing as PNG or SVG.

## Where your data goes

Your diagram stays in your browser. The site has no server part and no account.

- The page loads files from its own address only. The content security policy in `index.html`
  enforces the limit.
- The browser keeps an autosave of the latest diagram. Save a `.homelab.json` file to keep a copy.
- On GitHub Pages, sites under one `<user>.github.io` address share browser storage. Other sites of
  the same user can read the autosave.

## Icons

The editor has a set of built-in icons. You can also add your own pictures (SVG, PNG, JPG, WebP
or ICO). Your pictures are saved inside the diagram file. The editor downloads no icons.

## Publish

1. In the repository on GitHub, open **Settings**, then **Pages**. Set **Source** to
   **GitHub Actions**.
2. Open **Actions**, choose **Pages**, then **Run workflow** on `main`.

The workflow tests and builds the site before publishing. Pushing alone publishes nothing.

## Build and test

The **CI** workflow on GitHub Actions builds and tests pushes to `main` and pull requests. On a
computer with the .NET SDK named in `global.json`, the same steps are:

```bash
dotnet restore
dotnet test
scripts/build-site.sh /homelab-diagram/
node tests/site/smoke.mjs dist/site /homelab-diagram/
```

The last command needs Node 24 and Google Chrome.

## Source and license

The code is a copy of [Goblinmine/homelab-diagram](https://github.com/Goblinmine/homelab-diagram)
(MIT license, commit `4710990`). See [LICENSE](LICENSE). The Fira fonts have their own license in
`src/HomelabDiagram.App/wwwroot/fonts`.
The published site also carries the MIT notices of .NET and YamlDotNet from `notices/`.

Changes from the source:

- The local server, the AI assistant connection, the Docker image and the release downloads are removed.
- The icon downloads and the link to the preview site are removed.
- The example diagrams use built-in icons.
- The content security policy and the browser test are new.
