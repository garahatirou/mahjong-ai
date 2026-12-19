"""34 tile counts. Red fives share a slot with ordinary fives."""
from functools import lru_cache

CODES = [str(i % 9 + 1) + "mpsz"[i // 9] for i in range(34)]
INDEX = {code: i for i, code in enumerate(CODES)}
INDEX.update({"0" + suit: INDEX["5" + suit] for suit in "mps"})
OUTSIDE = {i for i in range(34) if i >= 27 or i % 9 in (0, 8)}


def counts(hand):
    result = [0] * 34
    for tile in hand:
        result[INDEX[tile["code"]]] += 1
    return result


@lru_cache(maxsize=16384)
def shapes(tiles, honors):
    """For each (complete sets, pair used as head), keep the most partial sets."""
    i = next((k for k, n in enumerate(tiles) if n), None)
    if i is None:
        return ((0, 0, 0),)
    best = {}

    def take(indices, sets=0, head=0, partial=0):
        rest = list(tiles)
        for k in indices:
            rest[k] -= 1
        for s, h, p in shapes(tuple(rest), honors):
            if h + head <= 1:
                key = (s + sets, h + head)
                best[key] = max(best.get(key, 0), p + partial)

    take([i])
    if tiles[i] >= 3:
        take([i, i, i], sets=1)
    if tiles[i] >= 2:
        take([i, i], head=1)
        take([i, i], partial=1)
    if not honors:
        for j in (i + 1, i + 2):
            if j < 9 and tiles[j]:
                take([i, j], partial=1)
        if i <= 6 and tiles[i + 1] and tiles[i + 2]:
            take([i, i + 1, i + 2], sets=1)
    return tuple((s, h, p) for (s, h), p in best.items())


@lru_cache(maxsize=16384)
def combine(left, right):
    best = {}
    for s, h, p in left:
        for t, g, q in right:
            if h + g <= 1:
                key = (s + t, h + g)
                best[key] = max(best.get(key, 0), p + q)
    return tuple((s, h, p) for (s, h), p in best.items())


def shanten(c, fixed=0):
    groups = [shapes(tuple(c[i:i + 9]), i == 27) for i in (0, 9, 18, 27)]
    options = combine(combine(groups[0], groups[1]), combine(groups[2], groups[3]))
    normal = min(8 - 2 * (s + fixed) - min(p, 4 - s - fixed) - h for s, h, p in options)
    if fixed:
        return normal
    pairs = 6 - sum(n >= 2 for n in c) + max(0, 7 - sum(n > 0 for n in c))
    orphans = 13 - sum(c[i] > 0 for i in OUTSIDE) - any(c[i] >= 2 for i in OUTSIDE)
    return min(normal, pairs, orphans)


def outs(c, distance, fixed, unseen):
    total = 0
    for i, code in enumerate(CODES):
        if c[i] < 4 and unseen[code]:
            c[i] += 1
            if shanten(c, fixed) < distance:
                total += unseen[code]
            c[i] -= 1
    return total
