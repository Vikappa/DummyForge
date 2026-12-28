# DummyForge website

Static GitHub Pages landing page for [DummyForge](https://github.com/Vikappa/DummyForge), hosted from the `site` branch.

## Structure

- `src/`: the website, including HTML, CSS, JS, assets, verification file, sitemap and llms.txt. Edit files here.
- Root HTML files: compatibility redirects from the old URL paths to their canonical equivalents under `src/`.
- Root `sitemap.xml`: sitemap index pointing at `src/sitemap.xml`.
- `.github/workflows/deploy-site.yml`: stages only the site files and redirects at their public paths; no mod code in the Actions artifact.

## Local preview

Run `python3 -m http.server 8000` from the repository root, then open http://localhost:8000/src/.

## Deploy

In **Settings → Pages → Build and deployment → Source**, prefer **GitHub Actions**. The workflow publishes the same URL layout as the branch-publishing fallback; the canonical pages, sitemap and assets remain under `/DummyForge/src/` either way. The repository root redirects to the site, and the previous root-level guide URLs redirect to their canonical counterparts.

Canonical home: https://vikappa.github.io/DummyForge/src/

Sitemap: https://vikappa.github.io/DummyForge/src/sitemap.xml (also reachable via the sitemap index at https://vikappa.github.io/DummyForge/sitemap.xml).

Search Console: the project root URL-prefix property includes all these URLs; an existing `/src/` property can submit the canonical sitemap directly. Verification files at both paths are preserved. No Node or external build dependency required.

## SEO verification

Run `python3 scripts/check_pages.py check` to check the source. The workflow validates the staged artifact before deployment, then checks the live sitemap index, sitemap, all canonical pages, legacy HTML redirects and Google verification files for HTTP 200 and matching metadata. Do not resubmit a sitemap to Search Console until the live verification step succeeds.
