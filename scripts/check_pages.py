#!/usr/bin/env python3
"""Build a Pages artifact and check that its canonical URLs actually work."""
import argparse
from html.parser import HTMLParser
from pathlib import Path
import time
from urllib.parse import unquote, urljoin, urlsplit
from urllib.request import Request, urlopen
from xml.etree import ElementTree as ET

PROJECT = "https://vikappa.github.io/DummyForge/"
BASE = PROJECT + "src/"
NS = {"s": "http://www.sitemaps.org/schemas/sitemap/0.9"}
SOURCE = Path("src")
SITEMAP = BASE + "sitemap.xml"


def require(condition, message):
    if not condition:
        raise ValueError(message)


class Page(HTMLParser):
    def __init__(self, html):
        super().__init__()
        self.canonicals = []
        self.og_urls = []
        self.links = []
        self.refreshes = []
        self.feed(html)

    def handle_starttag(self, tag, attrs):
        attrs = dict(attrs)
        if tag == "link" and "canonical" in attrs.get("rel", "").split():
            self.canonicals.append(attrs.get("href"))
        if tag == "meta":
            if attrs.get("property") == "og:url":
                self.og_urls.append(attrs.get("content"))
            if attrs.get("property") == "og:image":
                self.links.append(attrs.get("content"))
            if attrs.get("http-equiv", "").lower() == "refresh":
                self.refreshes.append(attrs.get("content"))
        for attr in ("href", "src"):
            if attrs.get(attr):
                self.links.append(attrs[attr])


def sitemap_urls(xml):
    root = ET.fromstring(xml)
    require(root.tag == "{" + NS["s"] + "}urlset", "Invalid sitemap root")
    urls = [node.text for node in root.findall("s:url/s:loc", NS)]
    require(BASE in urls and len(urls) == len(set(urls)), "Missing home or duplicate sitemap URLs")
    for url in urls:
        require(url and url.startswith(BASE), f"Unexpected sitemap URL: {url}")
        require(not url.startswith(BASE + "src/"), f"Nested source URL: {url}")
        require(not urlsplit(url).query and not urlsplit(url).fragment, f"Noncanonical URL: {url}")
    return urls


def relative_path(url):
    path = unquote(urlsplit(url).path[len(urlsplit(BASE).path):])
    require(".." not in Path(path).parts, f"Invalid site path: {url}")
    return Path(path) / "index.html" if not path or path.endswith("/") else Path(path)


def check_page(html, url):
    page = Page(html)
    require(page.canonicals == [url], f"Wrong canonical for {url}: {page.canonicals}")
    require(page.og_urls == [url], f"Wrong og:url for {url}: {page.og_urls}")
    require(not page.refreshes, f"Canonical page is a redirect: {url}")
    require(BASE + "src/" not in html, f"Nested source URL in {url}")
    return page


def check_index(xml):
    root = ET.fromstring(xml)
    require(root.tag == "{" + NS["s"] + "}sitemapindex", "Invalid sitemap index")
    locations = [node.text for node in root.findall("s:sitemap/s:loc", NS)]
    require(locations == [SITEMAP], f"Wrong sitemap index: {locations}")


def check_redirect(html, old_url, target):
    page = Page(html)
    require(page.canonicals == [target], f"Wrong redirect canonical at {old_url}")
    require(len(page.refreshes) == 1, f"Missing redirect at {old_url}")
    delay, sep, destination = page.refreshes[0].partition(";")
    require(delay.strip() == "0" and sep and destination.strip().lower().startswith("url="),
            f"Invalid meta refresh at {old_url}")
    require(urljoin(old_url, destination.strip()[4:]) == target, f"Wrong redirect target at {old_url}")


def check_local(root):
    source = root / "src"
    check_index((root / "sitemap.xml").read_bytes())
    urls = sitemap_urls((source / "sitemap.xml").read_bytes())
    expected = {relative_path(url) for url in urls}
    pages = {p.relative_to(source) for p in source.rglob("*.html") if not p.name.startswith("google")}
    require(expected == pages, f"Sitemap/HTML mismatch: {expected ^ pages}")

    for url in urls:
        path = relative_path(url)
        page = check_page((source / path).read_text(encoding="utf-8"), url)
        for link in page.links:
            target = urljoin(url, link)
            if target.startswith(PROJECT):
                require(target.startswith(BASE), f"Noncanonical internal link in {url}: {target}")
                require((source / relative_path(target)).is_file(), f"Broken internal link in {url}: {target}")
        old_url = PROJECT + url[len(BASE):]
        check_redirect((root / path).read_text(encoding="utf-8"), old_url, url)

    llms = (source / "llms.txt").read_text(encoding="utf-8")
    for url in urls:
        require(f"({url})" in llms, f"Missing canonical URL in llms.txt: {url}")
    for path in source.glob("google*.html"):
        require((root / path.name).read_bytes() == path.read_bytes(),
                f"Search Console verification mismatch: {path.name}")
    print(f"Validated {len(urls)} canonical pages, root redirects, sitemap and local links.", flush=True)


def get(url):
    request = Request(url, headers={"User-Agent": "DummyForge-Pages-Check/1.0", "Cache-Control": "no-cache"})
    with urlopen(request, timeout=20) as response:
        require(response.status == 200 and response.geturl() == url, f"Expected direct HTTP 200: {url}")
        return response.read()


def verify_once():
    expected = sitemap_urls((SOURCE / "sitemap.xml").read_bytes())
    check_index(get(PROJECT + "sitemap.xml"))
    live = sitemap_urls(get(SITEMAP))
    require(set(live) == set(expected), "Published sitemap differs from source")
    for url in live:
        check_page(get(url).decode("utf-8"), url)
        old_url = PROJECT + url[len(BASE):]
        check_redirect(get(old_url).decode("utf-8"), old_url, url)
    for path in SOURCE.glob("google*.html"):
        for base in (PROJECT, BASE):
            require(get(base + path.name).strip() == path.read_bytes().strip(),
                    f"Wrong Google verification file at {base + path.name}")
    print(f"HTTP 200 verified: sitemap index, sitemap, {len(live)} canonical pages, redirects and verification files.",
          flush=True)


def verify_live():
    # Allow for Pages/CDN propagation and overlapping deployments.
    consecutive = 0
    last_error = None
    for attempt in range(12):
        try:
            verify_once()
            consecutive += 1
            if consecutive == 2:
                return
        except (OSError, ValueError, ET.ParseError) as error:
            consecutive = 0
            last_error = error
            print(f"Verification attempt {attempt + 1}: {error}", flush=True)
        if attempt < 11:
            time.sleep(15)
    raise SystemExit(f"Published website failed verification: {last_error}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("command", choices=["check", "verify-live"])
    parser.add_argument("--root", type=Path, default=Path("."))
    args = parser.parse_args()
    if args.command == "check":
        check_local(args.root)
    else:
        verify_live()
