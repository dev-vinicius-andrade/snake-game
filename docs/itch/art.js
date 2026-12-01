// Shared by cover.html and banner.html: the pixel snakes, shots and food of the pictures of the itch.io page.
// Snakes are drawn the way the game draws them: blocks along a path, the head a lighter one with eyes.
const cover = document.getElementById("art");
function block(x, y, color, cls = "px", size) {
  const el = document.createElement("div");
  el.className = cls === "px" ? "px" : `px ${cls}`;
  el.style.left = `${x}px`;
  el.style.top = `${y}px`;
  el.style.background = color;
  if (size) { el.style.width = `${size}px`; el.style.height = `${size}px`; }
  cover.appendChild(el);
  return el;
}
function snake(points, colors, headColor, size = 15) {
  points.forEach(([x, y], index) => {
    const head = index === points.length - 1;
    const el = block(x, y, head ? headColor : colors[index % colors.length], "px", size);
    if (head) {
      for (const dx of [3, size - 6]) {
        const eye = document.createElement("div");
        eye.style.cssText = `position:absolute;top:3px;left:${dx}px;width:3px;height:3px;background:#0b0d17`;
        el.appendChild(eye);
      }
    }
  });
}
const wave = (x0, y0, n, step, amp, period, phase = 0) =>
  Array.from({ length: n }, (_, i) => [x0 + i * step, Math.round((y0 + Math.sin((i + phase) / period) * amp) / 5) * 5]);
