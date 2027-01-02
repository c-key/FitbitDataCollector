const SVG = 'http://www.w3.org/2000/svg';

/** Setzt Attribute einzeln, denn die Content-Security-Policy verbietet Styles im Markup. */
export function svg(name, attributes, text) {
  const element = document.createElementNS(SVG, name);
  Object.entries(attributes).forEach(([key, value]) => element.setAttribute(key, value));
  if (text !== undefined) {
    element.textContent = text;
  }

  return element;
}
