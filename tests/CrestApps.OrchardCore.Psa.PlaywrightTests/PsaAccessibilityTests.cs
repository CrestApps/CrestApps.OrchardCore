using System.Text.Json;
using CrestApps.OrchardCore.Psa.PlaywrightTests.Infrastructure;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.Psa.PlaywrightTests;

/// <summary>
/// A repeatable WCAG 2.2 AA check of the PSA pages (WP16-T07). The repository has no axe engine, so the page is checked by
/// a small script for what can be decided from the DOM: the page language, a single first-level heading and headings
/// that don't skip a level, a name for every form control, button and link, text alternatives of images, no positive
/// <c>tabindex</c> (focus order follows the page), a visible focus indicator on the first controls reached with the
/// Tab key, and the contrast of text against its background (4.5:1, or 3:1 for large text). What the script can't
/// decide is checked by hand and listed in <c>docs/engineering/psa/accessibility.md</c>.
/// </summary>
public sealed class PsaAccessibilityTests
{
    // Reads the page and returns one line per finding: "rule: element: detail".
    private const string CheckScript = """
        () => {
          const findings = [];
          const visible = el => {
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
            if (rect.width < 24 || rect.height < 24) findings.push('target-size: ' + describe(button) + ': ' + Math.round(rect.width) + ' x ' + Math.round(rect.height) + ' px');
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
        () => {
          const el = document.activeElement;
          if (!el || el === document.body) return null;
          const style = getComputedStyle(el);
          const shown = (style.outlineStyle !== 'none' && parseFloat(style.outlineWidth) > 0) || (style.boxShadow && style.boxShadow !== 'none');
          let text = el.tagName.toLowerCase();
          if (el.id) text += '#' + el.id;
          const label = (el.innerText || el.value || el.getAttribute('aria-label') || '').trim().replace(/\s+/g, ' ').slice(0, 40);
          return { element: label ? text + ' "' + label + '"' : text, shown };
        }
        """;

    // Findings in Orchard Core's markup and in third-party scripts, not in this repository: the admin theme's user menu
    // button, the admin list's select-all box, the front theme's layout without a page language, and the map's
    // attribution link.
    private static readonly string[] _upstream =
    [
        "button-link-name: button#navbarDropdown:",
        "control-name: input#select-all ",
        "page-language: html:",
        "contrast: a \"Leaflet\":",
    ];

    private readonly PsaSiteFixture _site;

    public PsaAccessibilityTests(PsaSiteFixture site)
    {
        _site = site;
    }

    [Theory]
    [InlineData("Admin/psa/get-started")]
    [InlineData("Admin/Settings/psa")]
    [InlineData("Admin/tickets")]
    [InlineData("Admin/tickets/templates")]
    [InlineData("Admin/tickets/recurring")]
    [InlineData("Admin/tickets/escalations")]
    [InlineData("Admin/agreements")]
    [InlineData("Admin/projects")]
    [InlineData("Admin/resource-planning")]
    [InlineData("Admin/resource-planning/allocations")]
    [InlineData("Admin/time/approvals")]
    [InlineData("Admin/commerce/billing-review")]
    [InlineData("Admin/commerce/unbilled-charges")]
    [InlineData("Admin/invoices")]
    [InlineData("Admin/assets")]
    [InlineData("Admin/expenses/reports")]
    [InlineData("Admin/my-work/expenses")]
    [InlineData("Admin/Reports/view/psa-kpis")]
    [InlineData("Admin/psa/insights")]
    [InlineData("Admin/integrations/rmm/alerts")]
    [InlineData("Admin/purchase-orders")]
    [InlineData("Admin/work-orders")]
    [InlineData("Admin/dispatch/board")]
    [InlineData("portal")]
    public async Task Page_MeetsTheCheckedWcagRules(string path)
    {
        _site.SkipWhenUnavailable();

        // Arrange
        await using var context = await _site.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = _site.SiteUrl.ToString() });
        var page = await context.NewPageAsync();
        await page.GotoAsync("Login");
        await page.Locator("input[name='LoginForm.UserName']").FillAsync(_site.UserName);
        await page.Locator("input[name='LoginForm.Password']").FillAsync(_site.Password);
        await page.Locator("form:has(input[name='LoginForm.UserName']) button[type='submit']").First.ClickAsync();
        await page.WaitForURLAsync(url => !url.Contains("/Login", StringComparison.OrdinalIgnoreCase));

        // Act
        var response = await page.GotoAsync(path);
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var findings = (await page.EvaluateAsync<string[]>(CheckScript)).ToList();

        // The first controls reached with the Tab key show where the focus is.
        await page.Locator("body").ClickAsync(new LocatorClickOptions { Position = new Position { X = 1, Y = 1 } });

        for (var press = 0; press < 15; press++)
        {
            await page.Keyboard.PressAsync("Tab");
            var focus = await page.EvaluateAsync<JsonElement?>(FocusScript);

            if (focus is { ValueKind: JsonValueKind.Object } value && !value.GetProperty("shown").GetBoolean())
            {
                findings.Add($"focus-visible: {value.GetProperty("element").GetString()}: no outline or shadow when focused");
            }
        }

        // Assert
        Assert.True(response?.Ok, $"{path} answered {response?.Status}.");
        // Findings in markup this repository doesn't own are listed in docs/engineering/psa/accessibility.md, reported here, and
        // left out of the assertion.
        var upstream = findings.Where(finding => _upstream.Any(known => finding.StartsWith(known, StringComparison.Ordinal))).Distinct().ToList();
        var ours = findings.Except(upstream).Distinct().ToList();

        foreach (var finding in upstream)
        {
            TestContext.Current.TestOutputHelper?.WriteLine($"{path}: upstream: {finding}");
        }

        Assert.True(ours.Count == 0, $"{path}:{Environment.NewLine}{string.Join(Environment.NewLine, ours)}");
    }
}
