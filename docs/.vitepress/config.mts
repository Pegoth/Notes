import { defineConfig } from "vitepress"

const base = "/Notes/"

export default defineConfig({
  title: "Notes",
  description: "A self-hosted notes service with text and checklist notes, for the browser and Android",
  lang: "en",
  base,
  cleanUrls: true,
  // The working notes stay in the repo
  srcExclude: ["internal/**"],
  // The setup page names the addresses of the local servers
  ignoreDeadLinks: "localhostLinks",
  head: [["link", { rel: "icon", type: "image/svg+xml", href: `${base}logo.svg` }]],
  markdown: {
    anchor: { slugify },
    config: md => {
      md.renderer.rules.html_block = md.renderer.rules.html_inline = (tokens, i) => fixImages(tokens[i].content)
    }
  },
  themeConfig: {
    logo: "/logo.svg",
    nav: [
      { text: "Guide", link: "/guide/features", activeMatch: "/guide/" },
      { text: "Development", link: "/development/setup", activeMatch: "/development/" },
      { text: "Architecture", link: "/architecture/overview", activeMatch: "/architecture/" },
      { text: "Changelog", link: "/changelog" }
    ],
    sidebar: [
      {
        text: "Guide",
        collapsed: false,
        base: "/guide/",
        items: [
          { text: "Features", link: "features" },
          { text: "Running the server", link: "server" },
          { text: "Configuration", link: "configuration" },
          { text: "The web app", link: "web-app" },
          { text: "Text formatting", link: "text-formatting" },
          { text: "Sharing notes", link: "sharing" },
          { text: "The Android app", link: "android-app" },
          { text: "Account security", link: "account-security" },
          { text: "Connecting an AI app", link: "ai-apps" }
        ]
      },
      {
        text: "Development",
        collapsed: true,
        base: "/development/",
        items: [
          { text: "Setting up", link: "setup" },
          { text: "Tests", link: "tests" },
          { text: "Conventions", link: "conventions" },
          { text: "Documentation", link: "documentation" },
          { text: "Android development", link: "android" },
          { text: "Releases", link: "releases" }
        ]
      },
      {
        text: "Architecture",
        collapsed: true,
        base: "/architecture/",
        items: [
          { text: "Overview", link: "overview" },
          { text: "Server", link: "server" },
          { text: "Sessions and authentication", link: "authentication" },
          { text: "Sync", link: "sync" },
          { text: "Sharing", link: "sharing" },
          { text: "History", link: "history" },
          { text: "AI apps", link: "ai-apps" },
          { text: "Web client", link: "web-client" },
          { text: "Text formatting", link: "text-formatting" },
          { text: "Android app", link: "android-app" }
        ]
      },
      { text: "Changelog", link: "/changelog" }
    ],
    outline: [2, 3],
    search: { provider: "local" },
    socialLinks: [{ icon: "github", link: "https://github.com/Pegoth/Notes" }]
  }
})

/** The id of a heading as GitHub makes it, so that links to headings work there and here. */
function slugify(title: string) {
  return title.trim().toLowerCase().replace(/[^\p{L}\p{N}\p{M}\p{Pc}\- ]/gu, "").replace(/ /g, "-")
}

/** Pages name the images as GitHub needs them (../public/images/x.png), with their height, which VitePress's styles would ignore. */
function fixImages(html: string) {
  return html
    .replace(/href="(?:\.\.\/)*public\//g, `href="${base}`)
    .replace(/src="(?:\.\.\/)*public\//g, 'src="/')
    .replace(/ height="(\d+)"/g, ' loading="lazy" style="height: $1px"')
}
