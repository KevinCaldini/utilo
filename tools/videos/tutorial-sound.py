# Música do tutorial do Utilo Sound: calma, sem voz e sem batida. Pads quentes, um piano elétrico macio e sininhos bem ao fundo.
# python3 tutorial-sound.py <capitulos.json> <saida.wav>   (capítulos: [[início, duração, título, [cliques]], ...], da cena)
import json, sys, wave
import numpy as np

SR = 48000
caps = json.load(open(sys.argv[1]))
DUR = caps[-1][0] + caps[-1][1] + 1.2
N = int(SR * DUR)
seco, molhado = np.zeros((2, N), np.float32), np.zeros((2, N), np.float32)
rng = np.random.default_rng(1223)
BAT = 60 / 66          # 66 batidas por minuto
COMP = 4 * BAT
hz = lambda n: 440 * 2 ** ((n - 69) / 12)


def por(alvo, t, som, g, pan=0.0):
    i = int(t * SR)
    if i >= N or i < 0: return
    som = som[:N - i]
    alvo[0, i:i + len(som)] += som * g * np.cos((pan + 1) * np.pi / 4)
    alvo[1, i:i + len(som)] += som * g * np.sin((pan + 1) * np.pi / 4)


def pad(n, dur):
    m = int((dur + 2.6) * SR); t = np.arange(m, dtype=np.float32) / SR; f = hz(n)
    som = sum(np.sin(2 * np.pi * f * h * (1 + d) * t + rng.uniform(0, 6.28)) / h ** 2.1 for h in (1, 2, 3) for d in (-.0016, .0019))
    env = np.minimum(1, t / 1.9) * np.clip((dur + 2.6 - t) / 2.6, 0, 1)
    return som * (env * env * (3 - 2 * env)) * (1 + .1 * np.sin(2 * np.pi * .19 * t + n))


def piano(n, forca):
    t = np.arange(int(3.4 * SR), dtype=np.float32) / SR; f = hz(n)
    # piano elétrico: uma senoide dobrada por outra, que some depressa
    som = np.sin(2 * np.pi * f * t + (.9 * forca) * np.exp(-t * 5) * np.sin(2 * np.pi * f * 2 * t)) * np.exp(-t * 1.5)
    return som * np.minimum(1, t / .012) * np.clip((3.4 - t) / .4, 0, 1) * forca


def sino(n):
    t = np.arange(int(4 * SR), dtype=np.float32) / SR; f = hz(n)
    return (np.sin(2 * np.pi * f * t) * np.exp(-t * 1.3) + .3 * np.sin(2 * np.pi * f * 2.76 * t) * np.exp(-t * 4)) * np.minimum(1, t / .006)


# Mi bemol maior, com nonas; duas partes que se revezam para a repetição não cansar
A = [(39, [58, 62, 65, 67]), (36, [58, 60, 63, 67]), (44, [55, 60, 63, 70]), (46, [56, 60, 63, 65])]
B = [(41, [56, 60, 63, 67]), (43, [58, 62, 65, 70]), (44, [60, 63, 67, 70]), (46, [58, 60, 65, 68])]
FORMA = A + A + B + A + B + B
DESENHOS = [[0, 2, 3, 1], [1, 3, 2, 0], [0, 1, 3, 2]]
total = int(np.ceil((DUR - 5) / COMP))
for c in range(total):
    t0 = c * COMP
    baixo, notas = (39, [58, 62, 65, 67]) if c >= total - 2 else FORMA[c % len(FORMA)]
    for i, n in enumerate(notas): por(molhado, t0, pad(n, COMP), .05, (i - 1.5) * .45)
    por(seco, t0, pad(baixo, COMP), .085)
    if c < 1 or c >= total - 1: continue
    des = DESENHOS[(c // 4) % 3]
    for k in range(4):
        if k == 3 and c % 2: continue
        t = t0 + (k + (.5 if k % 2 else 0)) * BAT + rng.uniform(-.012, .012)
        som = piano(notas[des[k]] + (12 if (c // 8) % 2 and k == 2 else 0), .55 + .25 * rng.random())
        por(seco, t, som, .075, -.25 + .16 * k); por(molhado, t, som, .06, .25 - .16 * k)
    if c % 4 == 2:
        for k, n in enumerate((notas[3] + 12, notas[1] + 24)): por(molhado, t0 + (1.5 + 1.5 * k) * BAT, sino(n), .022, .5 - k)

# sons da tela, bem baixos: um sopro na troca de capítulo e um clique onde o mouse clica
def sopro(d):
    m = int(d * SR); x = np.cumsum(rng.standard_normal(m)); x -= np.convolve(x, np.ones(400) / 400, 'same')
    return (x / np.abs(x).max() * np.sin(np.pi * np.arange(m) / m) ** 2).astype(np.float32)

def clique():
    t = np.arange(int(.04 * SR)) / SR
    return (np.sin(2 * np.pi * 1900 * t) * np.exp(-t * 210) * .5 + np.sin(2 * np.pi * 240 * t) * np.exp(-t * 110) * .5).astype(np.float32)

for ini, d, _, cl in caps[1:]: por(molhado, ini + .02, sopro(.8), .03)
for ini, _, _, cl in caps:
    for q in cl: por(seco, ini + q, clique(), .07)

# sala: ruído que some em 3 s, sem os agudos e sem a lama dos graves
m = int(3.2 * SR); t = np.arange(m) / SR
nfft = 1 << int(np.ceil(np.log2(N + m)))
f = np.fft.rfftfreq(nfft, 1 / SR)
cor = 1 / np.sqrt(1 + (f / 2600) ** 4) * np.clip((f - 90) / 160, 0, 1)
saida = np.zeros((2, N))
for l in range(2):
    ir = rng.standard_normal(m) * np.exp(-t * 2.1) * np.minimum(1, t / .02)
    ir /= np.sqrt(np.sum(ir ** 2))
    saida[l] = seco[l] + molhado[l] * .55 + np.fft.irfft(np.fft.rfft(molhado[l] + seco[l] * .25, nfft) * np.fft.rfft(ir, nfft) * cor, nfft)[:N] * .9
borda = np.minimum(1, np.arange(N) / (1.2 * SR)) * np.clip((N - np.arange(N)) / (3.5 * SR), 0, 1)
saida *= borda
saida = np.tanh(saida / np.abs(saida).max() * 1.05) * .5
with wave.open(sys.argv[2], 'wb') as w:
    w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR)
    w.writeframes((saida.T * 32767).astype('<i2').tobytes())
