"""BasicAI decision policy. Only return an action supplied by the host."""
from mahjong import CODES, INDEX, OUTSIDE, counts, shanten, outs


def choose_call(state, hand, melds, actions, best, config, rules):
    seat_wind = 27 + (state["self"]["seat"] - state["round"]["dealer_seat"]) % 4
    wind = {"east": 27, "south": 28}.get(state["round"]["wind"], 29)

    def value(i):
        return i >= 31 or i in (seat_wind, wind)

    target = INDEX[state["target"]]
    c = counts(hand)
    current = shanten(c, len(melds))
    has_value = (any(value(INDEX[m["tiles"][0]]) for m in melds)
                 or any(value(i) and c[i] >= 3 for i in range(27, 34)))
    best_score = 0
    for call in actions:
        if call["action"] not in ("chi", "pon", "daiminkan"):
            continue
        kan = call["action"] == "daiminkan"
        if kan and not config["kan_enabled"]:
            continue
        used = [t for t in hand if t["id"] in call["tile_ids"]]
        keep = [t for t in hand if t["id"] not in call["tile_ids"]]
        valuable = value(target) or has_value
        simple = (rules.get("open_tanyao", True) and target not in OUTSIDE
                  and all(INDEX[x] not in OUTSIDE for m in melds for x in m["tiles"])
                  and all(INDEX[t["code"]] not in OUTSIDE for t in used)
                  and sum(INDEX[t["code"]] in OUTSIDE for t in keep) <= (0 if kan else 1))
        if not valuable and not simple:
            continue
        if kan:
            distance = shanten(counts(keep), len(melds) + 1)
        else:
            distance = min(shanten(counts(t for t in keep if t != discard), len(melds) + 1)
                           for discard in keep if CODES[INDEX[discard["code"]]] not in call["forbidden"])
        if distance > current or (distance == current and not kan and not value(target)):
            continue
        score = (current - distance) * 10 + (3 if kan else 0) + (2 if valuable else 1)
        if score > best_score:
            best, best_score = call, score
    return best


def choose(request, config, rules):
    actions = request["legal_actions"]
    for a in actions:
        if a["action"] in ("ron", "tsumo") or len(actions) == 1:
            return a
    state = request["state"]
    own = state["self"]
    seat = own["seat"]
    hand = list(own["hand"])
    if own["drawn_tile"]:
        hand.append(own["drawn_tile"])
    melds = state["players"][seat]["melds"]
    for a in actions:
        if a["action"] == "pass":
            return choose_call(state, hand, melds, actions, a, config, rules) if config["call_enabled"] else a

    fixed = len(melds)
    c = counts(hand)
    for a in actions:
        if a["action"] == "kyuushu_kyuuhai" and shanten(c) >= 3:
            return a
    for a in actions:
        if config["kan_enabled"] and a["action"] in ("ankan", "kakan"):
            rest = counts(t for t in hand if t["id"] not in a["tile_ids"])
            if shanten(rest, fixed + (a["action"] == "ankan")) <= shanten(c, fixed):
                return a

    riichi = config["riichi_enabled"] and any(a["action"] == "riichi" for a in actions)
    codes = {t["id"]: t["code"] for t in hand}
    w = state["wareme"]
    mark = w["seat"] if w["enabled"] else None
    factor = w["multiplier"] if w["enabled"] else 1
    expected = factor if seat == mark else (factor + 2) / 3
    candidates = {}
    for a in actions:
        if a["action"] == ("riichi" if riichi else "discard"):
            candidates.setdefault(codes[a["tile_id"]], a)

    def score(code):
        i = INDEX[code]
        c[i] -= 1
        distance = shanten(c, fixed)
        effective = outs(c, distance, fixed, state["unseen_tile_counts"])
        c[i] += 1
        bonus = (code[0] == "0") + state["dora"]["tiles"].count(CODES[i])
        safe = sum(factor if mark in (seat, p["seat"]) else 1 for p in state["players"]
                   if p["seat"] != seat and p["riichi"] and any(INDEX[r["code"]] == i for r in p["river"]))
        return (-distance * config["shanten_weight"] + effective / 34 * config["effective_tiles_weight"]
                - bonus * config["score_weight"] * expected + safe * config["defense_weight"])

    return candidates[max(candidates, key=score)]
