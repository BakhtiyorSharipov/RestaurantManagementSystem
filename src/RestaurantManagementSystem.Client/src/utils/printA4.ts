/**
 * Prints the element marked `a4-print-area` on an A4 page, instead of the 80 mm receipt
 * (index.css). The rules are added only while printing, so they win over the receipt's.
 */
const A4_PRINT_CSS = `
@media print {
  @page { size: A4; margin: 12mm; }
  html, body { width: auto !important; }
  .receipt-print-root { display: none !important; }
  .a4-print-area, .a4-print-area * { visibility: visible !important; color: #000 !important; }
  .a4-print-area {
    display: block !important;
    position: absolute;
    top: 0;
    left: 0;
    width: 100%;
    background: #fff !important;
    font-family: Arial, sans-serif;
    font-size: 11pt;
  }
  .a4-print-area table { width: 100%; border-collapse: collapse; }
  .a4-print-area th, .a4-print-area td { border-bottom: 1px solid #999; padding: 4px 6px; }
}`

export function printA4(): void {
    const style = document.createElement('style')
    style.textContent = A4_PRINT_CSS
    document.head.appendChild(style)

    const cleanUp = () => {
        style.remove()
        window.removeEventListener('afterprint', cleanUp)
    }

    window.addEventListener('afterprint', cleanUp)
    window.print()
    // Browsers that do not fire afterprint: print() has returned by now.
    window.setTimeout(cleanUp, 1000)
}
