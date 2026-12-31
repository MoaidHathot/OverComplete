"""Open the actual offline site at desktop and phone sizes."""
from pathlib import Path
from playwright.sync_api import sync_playwright

page_url = (Path(__file__).resolve().parents[1] / 'site/index.html').as_uri()
with sync_playwright() as pw:
    browser = pw.chromium.launch(channel='chrome', headless=True)
    for width, height in [(1440, 900), (390, 844), (320, 680)]:
        page = browser.new_page(viewport={'width': width, 'height': height}, reduced_motion='reduce')
        errors = []
        page.on('pageerror', lambda exc: errors.append(str(exc)))
        page.goto(page_url)
        buttons = page.locator('#choices button')
        assert buttons.count() == 24
        assert page.evaluate('document.documentElement.scrollWidth') <= width
        for mode in (True, False):
            page.locator('#sixel').set_checked(mode)
            for button in buttons.all():
                button.click()
                assert button.text_content() in page.locator('#command').text_content()
                assert button.get_attribute('aria-pressed') == 'true'
                page.locator('#preview').evaluate('image => image.decode()')
        page.wait_for_function('Array.from(document.querySelectorAll("video")).every(v => v.duration > 5)')
        assert page.evaluate('Array.from(document.images).every(i=>i.naturalWidth > 0)')
        assert not errors, errors
        print(f'PASS: {width}px, all palettes in both modes, both demos')
        page.close()
    browser.close()
