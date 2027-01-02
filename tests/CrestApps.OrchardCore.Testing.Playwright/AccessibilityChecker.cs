using System.Text.Json;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.Testing.Playwright;

/// <summary>
/// A repeatable check of a page against the WCAG 2.2 AA rules that can be decided from the DOM: the page language, a
/// single first-level heading and headings that don't skip a level, a name for every form control, button and link, a
/// minimum target size for buttons, text alternatives of images, no positive <c>tabindex</c>, a visible focus indicator on
/// the first controls reached with the Tab key, and the contrast of text against its background (4.5:1, or 3:1 for large
/// text). The repository has no axe engine; what the script can't decide (reading order, meaning, screen reader output)
/// is still checked by hand. What a closed <c>details</c> element holds is not on the page yet, so it is left out: open it
/// to check it.
/// </summary>
/// <remarks>
/// Each finding is one line, <c>rule: element: detail</c>. Findings in markup this repository does not own are matched by
/// their start (<see cref="UpstreamFindings"/>) so a suite can report them without failing.
/// </remarks>
public static class AccessibilityChecker
{
    private const string CheckScript = """
        () => {
          const findings = [];
          // What a closed details element holds isn't shown, but browsers still give it a size and no innerText.
          const folded = el => {
            for (let details = el.parentElement?.closest('details:not([open])'); details; details = details.parentElement?.closest('details:not([open])')) {
              if (!details.querySelector(':scope > summary')?.contains(el)) return true;
            }
            return false;
          };
          const visible = el => {
            if (folded(el)) return false;
            const style = getComputedStyle(el);
            const rect = el.getBoundingClientRect();
            return style.visibility !== 'hidden' && style.display !== 'none' && rect.width > 0 && rect.height > 0;
          };
          const describe = el => {
            let text = el.tagName.toLowerCase();
            if (el.id) text += '#' + el.id;
            else if (el.name) text += '[name=' + el.name + ']';
            else if (el.className && typeof el.className === 'string') text += '.' + el.className.trim().split(/\s+/).slice(0, 2).join('.');
            const label = (el.innerText || el.value || '').trim().replace(/\s+/g, ' ').slice(0, 40);
            return label ? text + ' "' + label + '"' : text;
          };
          const nameOf = el => {
            const labelledBy = el.getAttribute('aria-labelledby');
            if (labelledBy) {
              const text = labelledBy.split(/\s+/).map(id => document.getElementById(id)?.innerText || '').join(' ').trim();
              if (text) return text;
            }
            const aria = el.getAttribute('aria-label');
            if (aria && aria.trim()) return aria.trim();
            if (el.id) {
              const label = document.querySelector('label[for="' + CSS.escape(el.id) + '"]');
              if (label && label.innerText.trim()) return label.innerText.trim();
            }
            const wrapping = el.closest('label');
            if (wrapping && wrapping.innerText.trim()) return wrapping.innerText.trim();
            if (el.title && el.title.trim()) return el.title.trim();
            if (el.placeholder && el.placeholder.trim()) return el.placeholder.trim();
            return '';
          };

          if (!document.documentElement.lang) findings.push('page-language: html: no lang attribute');

          const headings = [...document.querySelectorAll('h1, h2, h3, h4, h5, h6')].filter(visible);
          const firstLevel = headings.filter(h => h.tagName === 'H1');
          if (firstLevel.length !== 1) findings.push('one-h1: page: ' + firstLevel.length + ' visible h1 headings');
          let previous = 0;
          for (const heading of headings) {
            const level = Number(heading.tagName[1]);
            if (previous && level > previous + 1) findings.push('heading-order: ' + describe(heading) + ': h' + previous + ' then h' + level);
            previous = level;
          }

          for (const control of document.querySelectorAll('input, select, textarea')) {
            const type = (control.getAttribute('type') || '').toLowerCase();
            if (['hidden', 'submit', 'button', 'reset', 'image'].includes(type) || !visible(control)) continue;
            if (!nameOf(control)) findings.push('control-name: ' + describe(control) + ': no label');
          }

          for (const control of document.querySelectorAll('button, a[href], [role=button], input[type=submit], input[type=button]')) {
            if (!visible(control)) continue;
            // A submit input without a value is named "Submit" by the browser.
            const text = (control.innerText || control.value || (control.matches('input[type=submit]') ? 'Submit' : '')).trim();
            const image = control.querySelector('img[alt]:not([alt=""])');
            if (!text && !nameOf(control) && !image) findings.push('button-link-name: ' + describe(control) + ': no accessible name');
          }

          // 2.5.8 Target Size (Minimum): buttons are at least 24 by 24 CSS pixels.
          for (const button of document.querySelectorAll('button, .btn, input[type=submit], input[type=button]')) {
            if (!visible(button) || button.matches('.visually-hidden, .visually-hidden *')) continue;
            const rect = button.getBoundingClientRect();
            // Orchard Core's own notifications are named, so their close button is told from one of ours.
            const notification = button.closest('.oc-notify-toast-container') ? '.oc-notify-toast-container ' : '';
            if (rect.width < 24 || rect.height < 24) findings.push('target-size: ' + notification + describe(button) + ': ' + Math.round(rect.width) + ' x ' + Math.round(rect.height) + ' px');
          }

          for (const image of document.querySelectorAll('img')) {
            if (visible(image) && !image.hasAttribute('alt')) findings.push('image-alt: ' + describe(image) + ': no alt attribute');
          }

          for (const el of document.querySelectorAll('[tabindex]')) {
            if (Number(el.getAttribute('tabindex')) > 0) findings.push('tabindex: ' + describe(el) + ': positive tabindex');
          }

          const parse = color => {
            const match = color.match(/rgba?\(([^)]+)\)/);
            if (!match) return null;
            const parts = match[1].split(/[ ,\/]+/).filter(Boolean).map(Number);
            return { r: parts[0], g: parts[1], b: parts[2], a: parts.length > 3 ? parts[3] : 1 };
          };
          const luminance = c => {
            const channel = v => { v /= 255; return v <= 0.03928 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4); };
            return 0.2126 * channel(c.r) + 0.7152 * channel(c.g) + 0.0722 * channel(c.b);
          };
          const background = el => {
            for (let node = el; node; node = node.parentElement) {
              const style = getComputedStyle(node);
              if (style.backgroundImage && style.backgroundImage !== 'none') return null;
              const color = parse(style.backgroundColor);
              if (color && color.a >= 0.99) return color;
            }
            return { r: 255, g: 255, b: 255, a: 1 };
          };
          const seen = new Set();
          for (const el of document.querySelectorAll('body *')) {
            if (!visible(el) || el.closest('[aria-hidden=true]')) continue;
            const ownText = [...el.childNodes].filter(n => n.nodeType === 3).map(n => n.textContent).join('').trim();
            if (!ownText) continue;
            const style = getComputedStyle(el);
            if (el.matches(':disabled, [disabled] *, .disabled, .disabled *')) continue;
            const fore = parse(style.color);
            const back = background(el);
            if (!fore || !back) continue;
            const ratio = (Math.max(luminance(fore), luminance(back)) + 0.05) / (Math.min(luminance(fore), luminance(back)) + 0.05);
            const size = parseFloat(style.fontSize);
            const bold = Number(style.fontWeight) >= 700;
            const needed = size >= 24 || (bold && size >= 18.66) ? 3 : 4.5;
            if (ratio < needed && fore.a > 0.5) {
              const key = style.color + '|' + style.backgroundColor + '|' + el.className;
              if (!seen.has(key)) {
                seen.add(key);
                findings.push('contrast: ' + describe(el) + ': ' + ratio.toFixed(2) + ':1, needs ' + needed + ':1 (' + style.color + ' on rgb(' + back.r + ', ' + back.g + ', ' + back.b + '))');
              }
            }
          }

          return findings;
        }
        """;

    // Whether the focused element shows where the focus is.
    private const string FocusScript = """
        async () => {
          const el = document.activeElement;
          if (!el || el === document.body) return null;
          // The last stop inside a date or time input is the browser's own picker button: the input is still the active
          // element but no longer matches :focus, and a page cannot style that button.
          if (el.matches('input[type=date], input[type=time], input[type=datetime-local], input[type=month], input[type=week]') && !el.matches(':focus')) return null;
          // A focus style can be a transition, read once it ended; one that never ends is read after a second.
          await Promise.race([
            Promise.all(el.getAnimations().map(animation => animation.finished.catch(() => null))),
            new Promise(resolve => setTimeout(resolve, 1000)),
          ]);
          const style = getComputedStyle(el);
          const outlined = outline => outline.outlineStyle !== 'none' && parseFloat(outline.outlineWidth) > 0;
          // A stretched link, such as the title of a card that is one link, draws its outline around the box it stretches to.
          const stretched = getComputedStyle(el, '::after');
          const shown = outlined(style) || (style.boxShadow && style.boxShadow !== 'none') || (stretched.content !== 'none' && outlined(stretched));
          let text = el.tagName.toLowerCase();
          if (el.id) text += '#' + el.id;
          const label = (el.innerText || el.value || el.getAttribute('aria-label') || '').trim().replace(/\s+/g, ' ').slice(0, 40);
          return { element: label ? text + ' "' + label + '"' : text, shown };
        }
        """;

    private const string OpenDialog = ".modal.show";

    /// <summary>
    /// The starts of findings in Orchard Core's markup and in third-party scripts, not in this repository: the admin
    /// theme's user menu button, the arrows of its pager (icons whose title is on the list item, not on the link), the admin
    /// list's select-all box, a front theme's layout without a page language, and the map's attribution link.
    /// </summary>
    public static IReadOnlyList<string> UpstreamFindings { get; } =
    [
        "button-link-name: button#navbarDropdown:",
        "button-link-name: a.page-link:",
        "control-name: input#select-all ",
        "page-language: html:",
        "contrast: a \"Leaflet\":",
    ];

    /// <summary>
    /// Checks the page as it is now, then presses Tab to check that the first controls show where the focus is: those of the
    /// page, or of a dialog that is open.
    /// </summary>
    /// <param name="page">The page, loaded.</param>
    /// <param name="tabPresses">How many controls to reach with the Tab key.</param>
    /// <returns>The findings, one line each, without duplicates.</returns>
    public static async Task<IReadOnlyList<string>> CheckAsync(IPage page, int tabPresses = 15)
    {
        ArgumentNullException.ThrowIfNull(page);

        var findings = (await page.EvaluateAsync<string[]>(CheckScript)).ToList();

        // A click beside an open dialog closes it, and the Tab key then goes through the page behind it instead of the dialog.
        if (await page.Locator(OpenDialog).CountAsync() == 0)
        {
            await page.Locator("body").ClickAsync(new LocatorClickOptions { Position = new Position { X = 1, Y = 1 } });
        }

        for (var press = 0; press < tabPresses; press++)
        {
            await page.Keyboard.PressAsync("Tab");
            var focus = await page.EvaluateAsync<JsonElement?>(FocusScript);

            if (focus is { ValueKind: JsonValueKind.Object } value && !value.GetProperty("shown").GetBoolean())
            {
                findings.Add($"focus-visible: {value.GetProperty("element").GetString()}: no outline or shadow when focused");
            }
        }

        return [.. findings.Distinct()];
    }

    /// <summary>
    /// Returns whether a finding is in markup this repository does not own.
    /// </summary>
    /// <param name="finding">The finding.</param>
    /// <param name="moreUpstreamFindings">More starts of upstream findings a suite knows of.</param>
    /// <returns><see langword="true"/> when the finding is upstream.</returns>
    public static bool IsUpstream(string finding, IEnumerable<string> moreUpstreamFindings = null)
        => UpstreamFindings.Concat(moreUpstreamFindings ?? []).Any(known => finding.StartsWith(known, StringComparison.Ordinal));
}
