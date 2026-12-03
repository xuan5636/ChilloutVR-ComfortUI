/* Reads the game's generated keyboard rows without taking over native key handlers. */
(function (root) {
    'use strict';
    var supportedFunctions = {
        BACKSPACE: true, TAB: true, SUBMIT: true, COPY: true, PASTE: true,
        LEFT: true, RIGHT: true, UP: true, DOWN: true
    };
    var shiftedSymbols = { '`':'~', '1':'!', '2':'@', '3':'#', '4':'$', '5':'%', '6':'^', '7':'&', '8':'*', '9':'(', '0':')', '-':'_', '=':'+' };

    function hasClass(element, name) {
        return !!(element && element.classList && element.classList.contains(name));
    }

    function attr(element, name) {
        return element && typeof element.getAttribute === 'function' ? element.getAttribute(name) : null;
    }

    function hasAttr(element, name) {
        return !!(element && typeof element.hasAttribute === 'function' && element.hasAttribute(name));
    }

    function weight(element) {
        if (hasClass(element, 'space')) return 10;
        if (hasClass(element, 'widest')) return 2.5;
        if (hasClass(element, 'wider')) return 2;
        if (hasClass(element, 'wide')) return 1.5;
        return 1;
    }

    function text(element) {
        var span = element && typeof element.querySelector === 'function' ? element.querySelector('span') : null;
        var value = span ? span.textContent : element && element.textContent;
        return typeof value === 'string' ? value : '';
    }

    function legacyItem(element) {
        if (hasClass(element, 'spacer')) return { key: null, shift: null, func: null, mod: null, lock: false, spacer: true, weight: 1.4 };
        var mod = attr(element, 'data-key-mod') || attr(element, 'data-key-mod-lock');
        if (mod) return { key: null, shift: null, func: null, mod: mod, lock: hasAttr(element, 'data-key-mod-lock'), weight: weight(element) };
        var func = attr(element, 'data-key-func');
        if (func) return supportedFunctions[func] ? { key: null, shift: null, func: func, mod: null, lock: false, weight: weight(element) } : null;
        var key = attr(element, 'data-key');
        if (key == null && hasClass(element, 'space')) key = ' ';
        if (key == null) return null;
        return { key: key, shift: attr(element, 'data-key-shift') || key, func: null, mod: null, lock: false, weight: weight(element) };
    }

    function dynamicItem(element) {
        if (hasClass(element, 'spacer')) return { key: null, shift: null, func: null, mod: null, lock: false, spacer: true, weight: 1.4 };
        var func = attr(element, 'data-key-func');
        if (func === 'CAPS') return { key: null, shift: null, func: null, mod: 'CAPS', lock: true, weight: weight(element) };
        if (func === 'SHIFT') return { key: null, shift: null, func: null, mod: 'SHIFT', lock: false, weight: weight(element) };
        if (func) return supportedFunctions[func] ? { key: null, shift: null, func: func, mod: null, lock: false, weight: weight(element) } : null;
        if (hasClass(element, 'space')) return { key: ' ', shift: ' ', func: null, mod: null, lock: false, weight: 10 };
        if (!hasClass(element, 'keyboard-key') || hasClass(element, 'keyboard-func')) return null;
        var value = text(element);
        if (!value) return null;
        return { key: value, shift: shiftedSymbols[value] || value.toUpperCase(), func: null, mod: null, lock: false, weight: weight(element) };
    }

    function rows(element) {
        var result = [];
        var children = element && element.children ? element.children : [];
        for (var i = 0; i < children.length; i++) if (hasClass(children[i], 'keyboard-row')) result.push(children[i]);
        return result;
    }

    function mapRows(elements, convert) {
        var result = [];
        for (var i = 0; i < elements.length; i++) {
            var row = [], children = elements[i].children || [];
            for (var j = 0; j < children.length; j++) {
                var item = convert(children[j]);
                if (item) row.push(item);
            }
            if (!row.length) return null;
            result.push(row);
        }
        return result.length === 5 ? result : null;
    }

    function capture(parent) {
        if (!parent) return null;
        var keys = typeof parent.querySelector === 'function' ? parent.querySelector('#keyboard-keys') : null;
        var generated = rows(keys);
        var result = generated.length === 5 ? mapRows(generated, dynamicItem) : null;
        if (result) return result;

        // Older game builds shipped one toolbar row followed by five static key rows.
        var staticRows = rows(parent);
        if (staticRows.length === 6) return mapRows(staticRows.slice(1), legacyItem);
        return null;
    }

    root.ComfortKeyboardLayoutBridge = { capture: capture };
})(window);
