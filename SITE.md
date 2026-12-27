# DummyForge website

Static GitHub Pages landing page for [DummyForge](https://github.com/Vikappa/DummyForge). Hosted from the `site` branch.

## Structure

- `src/index.html`: content, semantics and SEO metadata.
- `src/styles.css`: responsive layout and theme.
- `src/main.js`: mobile navigation and dynamic footer year.
- `src/assets/`: local image assets sourced from the mod.
- `.github/workflows/deploy-site.yml`: deploys `src/` to GitHub Pages on pushes to `site`.

## Local preview

Run `python3 -m http.server 8000 -d src`, then open http://localhost:8000.

## Enable GitHub Pages

In the repository, open **Settings → Pages → Build and deployment → Source** and select **GitHub Actions**. The workflow will publish the `src/` directory on the next push to `site`, or manually via **Actions → Deploy DummyForge website to GitHub Pages → Run workflow**.

Expected default URL: https://vikappa.github.io/DummyForge/

No Node, dependencies or build step required.

## Branch-publishing fallback

If Pages is configured to deploy from the root of the `site` branch rather than GitHub Actions, the root `index.html` redirects to `src/`. This keeps the website reachable without duplicating HTML. Prefer GitHub Actions as the Pages source to serve the site directly at its root URL.
