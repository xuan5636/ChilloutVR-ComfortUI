/*
 * Offline regression using markup, control constructors, theme callback, and
 * scrollbar code from the locally installed game. No game files are written.
 * Windows: node tests/settings-compat0610.cjs [game directory] [assets directory]
 * Edge/Chromium can be selected with COMFORT_TEST_BROWSER.
 */
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { pathToFileURL } = require('node:url');
const { spawn } = require('node:child_process');
const { once } = require('node:events');
const { setTimeout: delay } = require('node:timers/promises');

const game = process.argv[2] || process.env.CVR_PATH || 'F:\\SteamLibrary\\steamapps\\common\\ChilloutVR';
const assets = path.resolve(process.argv[3] || path.join(__dirname, '../assets'));
const resources = path.join(game, 'ChilloutVR_Data', 'StreamingAssets', 'Cohtml', 'UIResources');
const read = (root, filename) => fs.readFileSync(path.join(root, filename), 'utf8');
const slice = (source, begin, end, name) => {
    const start = source.indexOf(begin);
    const stop = source.indexOf(end, start + 1);
    assert.ok(start >= 0 && stop > start, 'Could not locate ' + name + ' in the installed game assets');
    return source.slice(start, stop);
};
const browser = process.env.COMFORT_TEST_BROWSER || [
    process.env['ProgramFiles(x86)'], process.env.ProgramFiles, process.env.LOCALAPPDATA
].filter(Boolean).map(root => path.join(root, 'Microsoft', 'Edge', 'Application', 'msedge.exe'))
    .find(file => fs.existsSync(file));
assert.ok(browser, 'Set COMFORT_TEST_BROWSER to the path of Edge or Chromium');

const native = read(resources, 'CVRTest/ui.js');
const html = read(resources, 'CVRTest/index.html');
const settings = slice(html, '<div id="settings" class="content root-content hidden">', '<div id="search" class="content root-content hidden">', 'the Main settings page')
    .replace('content root-content hidden', 'content root-content in')
    .replace(/(src|href)="[^"]*"/gi, '$1=""');
const nativeCode = [
    slice(native, 'function inp_slider(_obj)', 'var sliders =', 'the slider constructor'),
    slice(native, 'function inp_segmented_control(_obj)', 'const segmentedControls =', 'the segmented constructor'),
    slice(native, 'function afterLayout(_callback', 'var dropdowns =', 'the modern dropdown constructor'),
    slice(native, 'function inp_toggle(_obj)', 'var toggles =', 'the toggle constructor'),
    slice(native, 'function updateDropDownOptions(_name', 'function displayKeyboard(_e)', 'the dropdown updates and slider step functions'),
    read(resources, 'Common/ViewColourHandler.js'),
].join('\n');
const arrow = Buffer.from(read(resources, 'CVRTest/gfx/dropdown-arrow.svg')).toString('base64');
const nativeStyle = [
    'CVRTest/ui.css', 'Common/tooltip.css', 'Common/scroll-view.css', 'Common/dist/bundle.css'
].map(file => read(resources, file)).join('\n')
    .replaceAll("url('gfx/dropdown-arrow.svg')", 'url(data:image/svg+xml;base64,' + arrow + ')');
const safeScript = code => '<script>' + code.replace(/<\/script/gi, '<\\/script') + '</script>';
const json = value => JSON.stringify(value).replaceAll('<', '\\u003c');
const page = [
    '<!doctype html><html><head><meta charset="UTF-8">',
    '<meta http-equiv="Content-Security-Policy" content="default-src \'none\'; script-src \'unsafe-inline\'; style-src \'unsafe-inline\'; img-src data:">',
    '<style>' + nativeStyle + '</style></head><body>',
    '<div class="wrapper"><div class="toolbar"></div><div id="root-page-container" class="root-container">' + settings + '</div></div>',
    '<pre id="fixture-result">PENDING</pre>',
    safeScript([
        'var errors=[]; window.addEventListener("error", function(e){if(e.message) errors.push(e.message);});',
        'var eventListeners=new Map(), saves=[], settings=[], dropdownElements=[], pauseScrolling=false;',
        'var engine={on(name, callback){if(!eventListeners.has(name))eventListeners.set(name,[]);eventListeners.get(name).push(callback);},call(name,...args){if(name==="CVRAppCallSaveSetting") saves.push(args);},trigger(name,...args){for(const cb of eventListeners.get(name)||[]) cb(...args);}};',
        'function saveGameSetting(setting, value){saves.push([setting.name, String(value)]);}',
        'function autoCalibrateHeight(){saves.push(["calibrate"]);}',
        'window.__comfortHost={preferences:{language:"zh",reducedMotion:true,palette:"lavender"}};',
        'window.__comfortStyles=' + json(read(assets, 'comfort.css')) + ';',
        'window.__comfortLocales=' + json(JSON.parse(read(assets, 'locales.json'))) + ';',
        'window.__comfortSettingsTranslations=' + json(JSON.parse(read(assets, 'settings-zh.json'))) + ';',
        nativeCode,
        'const general=(selector)=>document.querySelectorAll("#settings-general "+selector);',
        'for(const [selector, Class] of [[".inp_slider",inp_slider],[".inp_segmented_control",inp_segmented_control],[".inp_dropdown",inp_dropdown],[".inp_toggle",inp_toggle]]) for(const el of general(selector)) settings.push(new Class(el));',
        'const heightSetting=settings.find(setting=>setting.name==="GeneralPlayerHeight");heightSetting.updateValue(177);',
        'engine.trigger("ViewColourUpdate","4b1700","999999",0.9,255);',
        read(resources, 'Common/ScrollView.js'),
    ].join('\n')),
    safeScript(read(assets, 'comfort.js')),
    safeScript('(' + fixtureChecks.toString() + ')();'),
    '</body></html>',
].join('\n');

function fixtureChecks() {
    document.addEventListener('DOMContentLoaded', async function () {
        const result = document.querySelector('#fixture-result');
        const pass = [], failures = [];
        const check = (value, message, detail) => (value ? pass : failures).push(message + (value || !detail ? '' : ': ' + detail));
        const query = (s, within = document) => within.querySelector(s);
        const css = (el, pseudo) => getComputedStyle(el, pseudo);
        const rect = el => el.getBoundingClientRect();
        const inside = (inner, outer) => inner.left >= outer.left - 1 && inner.right <= outer.right + 1 && inner.top >= outer.top - 1 && inner.bottom <= outer.bottom + 1;
        const isVisible = el => !!el && css(el).display !== 'none' && css(el).visibility === 'visible' && rect(el).width > 0 && rect(el).height > 0;
        const pause = (ms = 120) => new Promise(resolve => setTimeout(resolve, ms));
        const mouseDown = el => el.dispatchEvent(new MouseEvent('mousedown', {bubbles:true, cancelable:true, button:0}));
        const keyDown = (el, key) => el.dispatchEvent(new KeyboardEvent('keydown', {key, bubbles:true, cancelable:true}));
        const same = (a,b) => JSON.stringify(a) === JSON.stringify(b);
        const hit = el => {
            const box = rect(el);
            const target = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
            return !!target && el.contains(target);
        };
        const col = value => {
            const swatch = document.createElement('span');
            swatch.style.backgroundColor = value; document.body.appendChild(swatch);
            const color = css(swatch).backgroundColor; swatch.remove(); return color;
        };
        const theme = name => col(document.documentElement.style.getPropertyValue('--cu-' + name).trim());
        try {
            await pause();
            const general = query('#settings-general');
            const bg = query('.settings-background', general);
            const region = query('#HomeInstanceCreationSettingRegion');
            const label = query(':scope > .dropdown-value', region);
            const regionCaption = query('.option-caption', region.closest('.row-wrapper'));
            const arrowNode = query(':scope > .dropdown-arrow', region);
            const choices = query(':scope > .valueList', region);
            const picker = key => query('.listValue[data-key="' + key + '"]', choices);
            const categoryTrack = query('#settings > .list-filter > .scroll-bar > .scroll-track');
            const contentTrack = query('#settings > .scroll-bar > .scroll-track');
            const trackParts = [categoryTrack, contentTrack];
            check(!!window.ComfortUI && !!query('#comfort-theme'), 'Comfort UI actually mounted');
            check(css(bg).backgroundColor === theme('bg'), 'settings panel uses the Comfort palette', css(bg).backgroundColor);
            for (const track of trackParts) {
                const thumb = query('.scroll-thumb', track.parentElement);
                check(css(track).backgroundColor === theme('hover') && css(thumb).backgroundColor === theme('muted'),
                    'native scrollbar track and thumb use distinct Comfort colors',
                    [css(track).backgroundColor, css(thumb).backgroundColor].join(' / '));
            }
            check(regionCaption.textContent.trim() === '初始家园房间地区', 'Home Instance Region caption is localized', regionCaption.textContent.trim());
            check(!region.classList.contains('cu-native-segments') && !query('.cu-segment-thumb', choices), 'modern region never becomes a synthetic segmented control');
            check(!isVisible(choices) && isVisible(label) && label.textContent.trim() === '欧洲' && hit(label), 'closed region displays its selected label with a clickable surface', label.textContent.trim());
            check(isVisible(arrowNode) && css(arrowNode).backgroundImage.includes('data:image/svg+xml') && arrowNode.parentElement === region &&
                (css(label, '::after').content === 'none' || css(label, '::after').display === 'none'),
                'modern region displays exactly one native arrow');
            check(inside(rect(label), rect(region)) && rect(label).width > rect(region).width * .8,
                'selected region text has nearly the full control width');
            const privacy = query('#HomeInstanceCreationSettingPrivacy');
            const privacyList = query('.valueList', privacy);
            check(!isVisible(privacyList), 'existing larger privacy dropdown starts closed');

            mouseDown(label);
            await pause();
            check(isVisible(choices) && region.classList.contains('open'), 'native mouse press opens region options');
            check(Array.from(choices.querySelectorAll('.listValue')).map(node=>node.textContent.trim()).join('|') === '欧洲|美国|亚洲',
                'all three region choices have single, localized labels',
                Array.from(choices.querySelectorAll('.listValue')).map(node=>node.textContent.trim()).join('|'));
            check(isVisible(picker('2')) && hit(picker('2')), 'native options are unobstructed and clickable',
                JSON.stringify([rect(choices).toJSON(), rect(picker('2')).toJSON()]));
            picker('2').click();
            await pause();
            check(same(saves.at(-1), [region.id, '2']) && !isVisible(choices) && label.textContent.trim() === '亚洲',
                'native option click saves the raw key and localizes the newly selected display value',
                JSON.stringify([saves.at(-1), css(choices).display, label.textContent.trim()]));
            mouseDown(label);
            await pause();
            keyDown(picker('0'), 'Enter');
            await pause();
            check(same(saves.slice(0, 2), [[region.id, '2'], [region.id, '0']]) && !isVisible(choices) && label.textContent.trim() === '欧洲',
                'keyboard option selection invokes the native click once', JSON.stringify(saves));

            updateDropDownOptions(region.id, [{key:'0',value:'Europe'},{key:'1',value:'US'},{key:'2',value:'Asia'}]);
            await pause();
            check(label.textContent.trim() === '欧洲' && picker('2').textContent.trim() === '亚洲', 'native option refresh keeps new label nodes localized');
            settings.find(setting=>setting.name===region.id).updateValue('2');
            await pause();
            check(label.textContent.trim() === '亚洲', 'game-driven region value changes localize the new caption');

            const privacyLabel = query('.dropdown-value', privacy);
            mouseDown(privacyLabel);
            await pause();
            const outerView = query('#settings > .list-content[data-scroll]');
            const privacyBar = privacyList.nextElementSibling;
            check(isVisible(privacyList) && privacy.classList.contains('up') && rect(privacyList).bottom <= rect(privacy).top + parseFloat(css(privacy).borderTopWidth),
                'long privacy list opens upward when it would extend below the settings pane',
                JSON.stringify([privacy.className,rect(privacy).toJSON(),rect(privacyList).toJSON()]));
            check(isVisible(privacyBar) && privacyBar.classList.contains('scroll-bar') &&
                inside(rect(query('.scroll-track',privacyBar)),rect(privacyList)) &&
                inside(rect(query('.scroll-thumb',privacyBar)),rect(privacyList)), 'long dropdown uses an in-bounds native scrollbar',
                JSON.stringify([rect(query('.scroll-track',privacyBar)).toJSON(),rect(privacyList).toJSON()]));
            const inheritedScroll = outerView.scrollTop;
            privacyList.dispatchEvent(new WheelEvent('wheel', {bubbles:true,cancelable:true,deltaY:200}));
            await pause();
            const offline = query('.listValue[data-key="Offline"]', privacyList);
            check(privacyList.scrollTop > 0 && outerView.scrollTop === inheritedScroll && hit(offline),
                'wheel scroll exposes the last option without scrolling the settings behind it', [privacyList.scrollTop,outerView.scrollTop].join(' / '));
            offline.click();
            await pause();
            check(same(saves.at(-1),[privacy.id,'Offline']) && !isVisible(privacyList) && !isVisible(privacyBar),
                'long dropdown saves its last option and hides its scrollbar');

            const height = query('#GeneralPlayerHeight');
            const heightRow = height.closest('.row-wrapper');
            const sliderWrap = query('.inp_slider_wrapper', heightRow);
            const bar = query('.inp_button_bar', heightRow);
            check(query('.option-caption', heightRow).textContent.trim() === '玩家身高', 'player height caption is localized');
            check(rect(sliderWrap).bottom <= rect(bar).top + 1 && inside(rect(bar), rect(heightRow)) &&
                Array.from(bar.children).every(node=>inside(rect(node),rect(bar))),
                'height slider and six controls fit without overlap or clipping',
                JSON.stringify([rect(heightRow).toJSON(),rect(sliderWrap).toJSON(),rect(bar).toJSON()]));
            const step = query('.inp_button', bar);
            check(hit(step), 'height step button remains reachable');
            step.click();
            check(same(saves.at(-1), ['GeneralPlayerHeight','172']), 'height step still saves the native value');
            const segmented = query('#GeneralHeadBobbingLevel');
            const segments = Array.from(segmented.querySelectorAll('.segmented-option'));
            check(segments.length === 3 && segments.every(node=>isVisible(node) && inside(rect(node),rect(segmented)) && hit(node)),
                'all three native Head Bobbing options remain visible and clickable');
            check(css(segments[2]).backgroundColor === theme('accent'), 'native Head Bobbing uses the selected color');
            mouseDown(segments[1]);
            check(same(saves.at(-1), [segmented.id,'1']) && segments[1].classList.contains('active'),
                'native Head Bobbing toggles and saves once');

            const content = query('#settings > .list-content[data-scroll]');
            const prevScroll = content.scrollTop;
            content.dispatchEvent(new WheelEvent('wheel', {bubbles:true, cancelable:true, deltaY:170}));
            await pause();
            check(content.scrollTop > prevScroll, 'native settings wheel scroll still moves the content', String(content.scrollTop));
            ScrollView.scrollTo(content, 0);
            await pause();

            ComfortUI.updatePreferences({...ComfortUI.getPreferences(), language:'en'}, true);
            ComfortUI.setMode(false);
            await pause();
            const originalColor = col(document.documentElement.style.getPropertyValue('--menu-primary-darker').trim());
            check(css(bg).backgroundColor === originalColor &&
                trackParts.every(track=>css(track).backgroundColor === originalColor),
                'original mode restores native panel and scroll-track colors', [css(bg).backgroundColor, originalColor].join(' / '));
            check(isVisible(arrowNode) && isVisible(label) && !isVisible(choices) &&
                label.textContent.trim() === 'Asia', 'original mode restores the native closed dropdown');
            mouseDown(label);
            await pause();
            picker('1').click();
            await pause();
            check(same(saves.at(-1), [region.id,'1']) && label.textContent.trim() === 'US' && !isVisible(choices),
                'original mode still uses native click and save');
            check(errors.length === 0, 'no page script errors', errors.join('; '));
        } catch (error) {
            failures.push(error.stack || String(error));
        }
        result.textContent = JSON.stringify({pass, failures});
    }, {once:true});
}

async function run() {
    const temp = fs.mkdtempSync(path.join(os.tmpdir(), 'comfort-settings-'));
    let worker, exited, session, stderr = '', browserError;
    try {
        const file = path.join(temp, 'settings.html');
        const profile = path.join(temp, 'profile');
        fs.writeFileSync(file, page, 'utf8');
        const url = pathToFileURL(file).href;
        worker = spawn(browser, [
            '--headless=new', '--mute-audio', '--no-first-run', '--disable-gpu', '--disable-extensions',
            '--disable-background-networking', '--disable-sync', '--disable-component-update',
            '--host-resolver-rules=MAP * ~NOTFOUND', '--no-proxy-server', '--window-size=2560,1440',
            '--remote-debugging-port=0', '--remote-debugging-address=127.0.0.1',
            '--user-data-dir=' + profile, url
        ], {stdio:['ignore','ignore','pipe'], windowsHide:true});
        worker.stderr.on('data', buf => { stderr = (stderr + buf).slice(-5000); });
        worker.on('error', err => { browserError = err; });
        exited = new Promise(resolve => worker.once('close', resolve));
        let target;
        for (let n = 0; n < 100 && !target; n++) {
            if (browserError) throw browserError;
            try {
                const port = Number(read(profile, 'DevToolsActivePort').split(/\r?\n/)[0]);
                if (port > 0) {
                    const tabs = await fetch('http://127.0.0.1:' + port + '/json/list', {signal:AbortSignal.timeout(1000)}).then(resp=>resp.json());
                    target = tabs.find(tab=>tab.type==='page' && tab.url === url);
                }
            } catch (_) {}
            if (!target) await delay(80);
        }
        assert.ok(target, 'headless test browser did not start: ' + stderr);
        session = new WebSocket(target.webSocketDebuggerUrl);
        await Promise.race([once(session, 'open'), delay(3000, null, {ref:false}).then(()=>{throw Error('DevTools timed out');})]);
        const readResult = id => new Promise((resolve, reject) => {
            const timeout = setTimeout(()=>{
                session.removeEventListener('message', onMessage);
                reject(Error('headless settings checks timed out: ' + stderr));
            }, 3000);
            function onMessage(event) {
                const message = JSON.parse(event.data);
                if (message.id !== id) return;
                clearTimeout(timeout);
                session.removeEventListener('message', onMessage);
                if (message.error) resolve(null); // Initial navigation may still be replacing the execution context.
                else if (message.result.exceptionDetails) reject(Error(JSON.stringify(message.result.exceptionDetails)));
                else resolve(message.result.result.value);
            }
            session.addEventListener('message', onMessage);
            session.send(JSON.stringify({
                id, method:'Runtime.evaluate', params:{returnByValue:true,
                    expression:'document.getElementById("fixture-result")?.textContent || null'}
            }));
        });
        let payload;
        for (let id=1; id<=120 && !payload; id++) {
            const value = await readResult(id);
            if (value && value !== 'PENDING') payload = JSON.parse(value);
            else await delay(75);
        }
        assert.ok(payload, 'headless settings checks timed out: ' + stderr);
        for (const failure of payload.failures) process.stderr.write('FAIL ' + failure + '\n');
        assert.equal(payload.failures.length, 0, payload.failures.length + ' settings compatibility checks failed; ' + payload.pass.length + ' passed');
        console.log('TOTAL ' + payload.pass.length + ' offline Main settings compatibility checks passed');
    } finally {
        if (session && session.readyState === WebSocket.OPEN) {
            session.send(JSON.stringify({id:900, method:'Browser.close'}));
            await Promise.race([exited, delay(2500, null, {ref:false})]);
            session.close();
        }
        if (worker && worker.exitCode === null) {
            worker.kill();
            await Promise.race([exited, delay(2500, null, {ref:false})]);
        }
        fs.rmSync(temp, {recursive:true, force:true, maxRetries:12, retryDelay:150});
    }
}
run().catch(error=>{console.error(error); process.exitCode=1;});
