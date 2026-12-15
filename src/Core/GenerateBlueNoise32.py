#!/usr/bin/env python3
"""Generate Wallflower's original 32x32 periodic void-and-cluster rank map.
No external data or packages. Integer toroidal Gaussian-like weights, deterministic
SHA-256 seed ordering, lowest-index tie breaking. Run from any directory.
"""
from hashlib import sha256
from pathlib import Path
from struct import pack

N = 32
COUNT = N * N
WEIGHTS = (1000, 801, 411, 135, 29, 4)
KERNEL = [(dx, dy, WEIGHTS[abs(dx)] * WEIGHTS[abs(dy)])
          for dy in range(-5, 6) for dx in range(-5, 6)]
SEED_COUNT = COUNT // 8

def generate():
    occupied = [False] * COUNT
    density = [0] * COUNT
    def change(i, sign):
        occupied[i] = sign == 1
        x, y = i % N, i // N
        for dx, dy, weight in KERNEL:
            density[((y + dy) % N) * N + (x + dx) % N] += sign * weight
    def cluster():
        return max((i for i in range(COUNT) if occupied[i]),
                   key=lambda i: (density[i], -i))
    def void():
        return min((i for i in range(COUNT) if not occupied[i]),
                   key=lambda i: (density[i], i))
    seed_order = sorted(range(COUNT), key=lambda i: sha256(
        b'Wallflower-2026-rank-map-v1:' + str(i).encode('ascii')).digest())
    for i in seed_order[:SEED_COUNT]:
        change(i, 1)
    # Relax the seed set. Each accepted move strictly reduces pair energy.
    for _ in range(100000):
        old = cluster()
        change(old, -1)
        new = void()
        if density[new] >= density[old]:
            change(old, 1)
            break
        change(new, 1)
    else:
        raise RuntimeError('Relaxation did not converge')
    seed = [i for i in range(COUNT) if occupied[i]]
    ranks = [-1] * COUNT
    for rank in range(SEED_COUNT - 1, -1, -1):
        i = cluster()
        ranks[i] = rank
        change(i, -1)
    for i in seed:
        change(i, 1)
    # Minimum occupied density is equivalent to maximum complementary density.
    for rank in range(SEED_COUNT, COUNT):
        i = void()
        ranks[i] = rank
        change(i, 1)
    assert sorted(ranks) == list(range(COUNT))
    return pack('<1024H', *ranks)

if __name__ == '__main__':
    data = generate()
    path = Path(__file__).with_name('BlueNoise32.bin')
    path.write_bytes(data)
    print(f'{path.name}: {len(data)} bytes; SHA-256 {sha256(data).hexdigest()}')
