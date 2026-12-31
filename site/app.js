const byId = (id) => document.getElementById(id);
let active = palettes[0];
function show(palette) {
  active = palette;
  for (const node of byId("choices").children)
    node.setAttribute(
      "aria-pressed",
      String(node.textContent === palette.name),
    );
  const src = `media/${palette.slug}${byId("sixel").checked ? "" : "-cells"}.webp`;
  byId("zoom").href = byId("preview").src = src;
  byId("preview").alt = `${palette.name} preview with ${palette.art} artwork`;
  byId("theme").textContent = palette.name;
  byId("theme").style.color = palette.color;
  byId("command").textContent = `Set-OverCompleteTheme '${palette.name}'`;
}
for (const theme of palettes) {
  const button = document.createElement("button");
  button.textContent = theme.name;
  button.style.setProperty(
    "--swatch",
    `linear-gradient(105deg,${theme.stops.join(",")})`,
  );
  button.onclick = () => show(theme);
  byId("choices").append(button);
}
byId("sixel").onchange = () => show(active);
show(active);
let clear;
for (const button of document.querySelectorAll("[data-copy]"))
  button.onclick = async () => {
    const target = byId(button.dataset.copy);
    try {
      await navigator.clipboard.writeText(target.textContent);
      byId("feedback").textContent = "Copied to clipboard";
    } catch {
      const range = document.createRange();
      range.selectNodeContents(target);
      getSelection().removeAllRanges();
      getSelection().addRange(range);
      byId("feedback").textContent = "Select Copy to copy the command";
    }
    clearTimeout(clear);
    clear = setTimeout(() => (byId("feedback").textContent = ""), 2300);
  };
