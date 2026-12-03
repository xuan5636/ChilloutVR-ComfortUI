/* Structural regression tests for the game's pre-2026 and dynamic keyboard DOMs. */
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');

const window = {};
vm.runInNewContext(fs.readFileSync(require('node:path').join(__dirname, '../assets/keyboard-layout-bridge.js'), 'utf8'), { window });
const bridge = window.ComfortKeyboardLayoutBridge;
function element(classes, attrs = {}, value = '', children = []) {
    const classSet = new Set(classes.split(/\s+/).filter(Boolean));
    return {
        id: attrs.id || '', children, textContent: value,
        classList: { contains: name => classSet.has(name) },
        getAttribute: name => Object.prototype.hasOwnProperty.call(attrs, name) ? attrs[name] : null,
        hasAttribute: name => Object.prototype.hasOwnProperty.call(attrs, name),
        querySelector: selector => selector === 'span' ? children.find(child => child.tagName === 'span') || null : null,
        tagName: attrs.tagName || ''
    };
}
const key = value => element('keyboard-key', {}, '', [element('', {tagName:'span'}, value)]);
const fn = name => element('keyboard-key', {'data-key-func':name}, name);
const row = (...children) => element('keyboard-row', {}, '', children);
const root = (children, keyHost) => {
    const result = element('keyboard', {}, '', children);
    result.querySelector = selector => selector === '#keyboard-keys' ? keyHost : null;
    return result;
};

const dynamicRows = [
    row(...'1234567890-='.split('').map(key), fn('BACKSPACE')),
    row(fn('TAB'), ...'qwertyuiop'.split('').map(key), key('['), key(']'), key('\\')),
    row(fn('CAPS'), ...'asdfghjkl'.split('').map(key), key(';'), key("'"), fn('SUBMIT')),
    row(fn('SHIFT'), ...'zxcvbnm'.split('').map(key), key(','), key('.'), key('/'), fn('UP'), element('keyboard-func spacer')),
    row(fn('CTRL'), fn('COPY'), fn('PASTE'), fn('LAYOUT'), element('keyboard-func wide', {}, 'Kana'), element('keyboard-key space', {}, '', [element('', {tagName:'span'}, ' ')]), fn('LEFT'), fn('DOWN'), fn('RIGHT'))
];
const keyHost = element('collapsible', {id:'keyboard-keys'}, '', dynamicRows);
const dynamicParent = root([row(fn('CLEAR')), keyHost], keyHost);
const actual = bridge.capture(dynamicParent);
assert.equal(actual.length, 5, 'captures the five rows generated inside #keyboard-keys');
assert.equal(actual[0][0].key, '1', 'reads a generated character from its span');
assert.equal(actual[0][0].shift, '!', 'preserves the Shift symbol for generated number-row keys');
assert.equal(actual[0].at(-1).func, 'BACKSPACE', 'retains supported native function keys');
assert.equal(actual[1][0].func, 'TAB', 'retains Tab at the start of the next row');
assert.equal(actual[2][0].mod, 'CAPS', 'maps the new Caps function to the modifier state');
assert.equal(actual[3][0].mod, 'SHIFT', 'maps the new Shift function to the modifier state');
assert.equal(actual[3].at(-1).spacer, true, 'preserves the native row spacer');
assert.equal(actual[3].at(-1).weight, 1.4, 'preserves the spacer width');
assert.equal(Array.from(actual[4], item => item.func || item.key).join('|'), 'COPY|PASTE| |LEFT|DOWN|RIGHT', 'drops controls unsupported by the multilingual renderer while keeping editing, space and navigation');
assert.equal(actual[4][2].weight, 10, 'keeps the wide space key');

const legacyRows = [row(fn('CLEAR'))];
legacyRows.push(row(element('keyboard-key', {'data-key':'`','data-key-shift':'~'}, '`'), fn('BACKSPACE')));
legacyRows.push(row(fn('TAB'), element('keyboard-key', {'data-key':'q'}, 'q')));
legacyRows.push(row(element('keyboard-mod', {'data-key-mod-lock':'CAPS'}, 'Caps'), element('keyboard-key', {'data-key':'a'}, 'a'), fn('SUBMIT')));
legacyRows.push(row(element('keyboard-mod', {'data-key-mod':'SHIFT'}, 'Shift'), element('keyboard-key', {'data-key':'z'}, 'z')));
legacyRows.push(row(fn('COPY'), fn('PASTE'), element('keyboard-key space', {'data-key':' '}, ' '), fn('LEFT'), fn('DOWN'), fn('RIGHT')));
assert.equal(bridge.capture(root(legacyRows, null)).length, 5, 'retains compatibility with five static rows from older game builds');
assert.equal(bridge.capture(element('keyboard', {}, '', [row(fn('CLEAR'))])), null, 'unknown structures safely leave the native keyboard untouched');
console.log('TOTAL 13 keyboard DOM compatibility checks passed');
