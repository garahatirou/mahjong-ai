"use strict";

// Red fives share a count with ordinary fives.
const codes = Array.from({length: 34}, (_, i) => String(i % 9 + 1) + "mpsz"[Math.floor(i / 9)]);
const index = code => "mpsz".indexOf(code[1]) * 9 + (code[0] === "0" ? 4 : Number(code[0]) - 1);
const outside = i => i >= 27 || i % 9 === 0 || i % 9 === 8;

function counts(hand) {
    const c = Array(34).fill(0);
    for (const tile of hand) c[index(tile.code)]++;
    return c;
}

function shanten(c, fixed = 0) {
    let best = 8;
    if (!fixed) {
        const pairs = 6 - c.filter(n => n >= 2).length + Math.max(0, 7 - c.filter(Boolean).length);
        const orphans = c.filter((_, i) => outside(i));
        best = Math.min(pairs, 13 - orphans.filter(Boolean).length - Number(orphans.some(n => n >= 2)));
    }

    // Try a triplet, head, partial group, sequence or isolated tile, restoring counts after each.
    function visit(i, sets, partials, head) {
        while (i < 34 && !c[i]) i++;
        if (i === 34) {
            best = Math.min(best, 8 - 2 * sets - Math.min(partials, 4 - sets) - head);
            return;
        }
        c[i]--;
        if (c[i] >= 2) {
            c[i] -= 2;
            visit(i, sets + 1, partials, head);
            c[i] += 2;
        }
        if (c[i]) {
            c[i]--;
            if (!head) visit(i, sets, partials, 1);
            visit(i, sets, partials + 1, head);
            c[i]++;
        }
        for (let d = 1; i < 27 && d <= 2 && i % 9 + d < 9; d++) {
            if (!c[i + d]) continue;
            c[i + d]--;
            if (d === 2 && c[i + 1]) {
                c[i + 1]--;
                visit(i, sets + 1, partials, head);
                c[i + 1]++;
            }
            visit(i, sets, partials + 1, head);
            c[i + d]++;
        }
        visit(i + 1, sets, partials, head);
        c[i]++;
    }
    visit(0, fixed, 0, 0);
    return best;
}

function outs(c, distance, fixed, unseen) {
    let total = 0;
    for (let i = 0; i < 34; i++) {
        if (c[i] >= 4 || !unseen[codes[i]]) continue;
        c[i]++;
        if (shanten(c, fixed) < distance) total += unseen[codes[i]];
        c[i]--;
    }
    return total;
}

module.exports = {codes, index, outside, counts, shanten, outs};
