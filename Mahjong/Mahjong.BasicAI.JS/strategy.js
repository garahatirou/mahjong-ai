"use strict";
const {codes, index, outside, counts, shanten, outs} = require("./mahjong");

function chooseCall(state, hand, melds, actions, best, config, rules) {
    const seatWind = 27 + (state.self.seat - state.round.dealer_seat + 4) % 4;
    const wind = {east: 27, south: 28}[state.round.wind] ?? 29;
    const value = i => i >= 31 || i === seatWind || i === wind;
    const target = index(state.target);
    const c = counts(hand);
    const current = shanten(c, melds.length);
    const hasValue = melds.some(m => value(index(m.tiles[0]))) || c.some((n, i) => value(i) && n >= 3);
    let bestScore = 0;
    for (const call of actions) {
        if (!["chi", "pon", "daiminkan"].includes(call.action)) continue;
        const kan = call.action === "daiminkan";
        if (kan && !config.kan_enabled) continue;
        const used = hand.filter(t => call.tile_ids.includes(t.id));
        const keep = hand.filter(t => !call.tile_ids.includes(t.id));
        const valuable = value(target) || hasValue;
        const simple = rules.open_tanyao && !outside(target)
            && melds.every(m => m.tiles.every(code => !outside(index(code))))
            && used.every(t => !outside(index(t.code)))
            && keep.filter(t => outside(index(t.code))).length <= (kan ? 0 : 1);
        if (!valuable && !simple) continue;
        const distance = kan ? shanten(counts(keep), melds.length + 1)
            : Math.min(...keep.filter(t => !call.forbidden.includes(codes[index(t.code)]))
                .map(discard => shanten(counts(keep.filter(t => t !== discard)), melds.length + 1)));
        if (distance > current || (distance === current && !kan && !value(target))) continue;
        const score = (current - distance) * 10 + (kan ? 3 : 0) + (valuable ? 2 : 1);
        if (score > bestScore) {
            bestScore = score;
            best = call;
        }
    }
    return best;
}

function choose(request, config, rules) {
    const {state, legal_actions: actions} = request;
    const win = actions.find(a => a.action === "ron" || a.action === "tsumo");
    if (win || actions.length === 1) return win || actions[0];
    const {seat, drawn_tile} = state.self;
    const hand = [...state.self.hand];
    if (drawn_tile) hand.push(drawn_tile);
    const melds = state.players[seat].melds;
    const pass = actions.find(a => a.action === "pass");
    if (pass) return config.call_enabled ? chooseCall(state, hand, melds, actions, pass, config, rules) : pass;

    const fixed = melds.length;
    const c = counts(hand);
    const abort = actions.find(a => a.action === "kyuushu_kyuuhai");
    if (abort && shanten(c) >= 3) return abort;
    if (config.kan_enabled) {
        for (const kan of actions.filter(a => a.action === "ankan" || a.action === "kakan")) {
            const rest = counts(hand.filter(t => !kan.tile_ids.includes(t.id)));
            if (shanten(rest, fixed + Number(kan.action === "ankan")) <= shanten(c, fixed)) return kan;
        }
    }

    const preferred = config.riichi_enabled && actions.some(a => a.action === "riichi") ? "riichi" : "discard";
    const w = state.wareme;
    const mark = w.enabled ? w.seat : null;
    const factor = w.enabled ? w.multiplier : 1;
    const expected = mark === seat ? factor : (factor + 2) / 3;
    const seen = new Set();
    let best, bestScore = -Infinity;
    for (const a of actions) {
        if (a.action !== preferred) continue;
        const code = hand.find(t => t.id === a.tile_id).code;
        if (seen.has(code)) continue;
        seen.add(code);
        const i = index(code);
        c[i]--;
        const distance = shanten(c, fixed);
        const effective = outs(c, distance, fixed, state.unseen_tile_counts);
        c[i]++;
        const bonus = Number(code[0] === "0") + state.dora.tiles.filter(d => d === codes[i]).length;
        let safe = 0;
        for (const p of state.players) {
            if (p.seat !== seat && p.riichi && p.river.some(r => index(r.code) === i))
                safe += mark === seat || mark === p.seat ? factor : 1;
        }
        const score = -distance * config.shanten_weight + effective / 34 * config.effective_tiles_weight
            - bonus * config.score_weight * expected + safe * config.defense_weight;
        if (score > bestScore) {
            bestScore = score;
            best = a;
        }
    }
    return best;
}

module.exports = {choose};
