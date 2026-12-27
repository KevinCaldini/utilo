# Músicas dos tutoriais do Utilo PDF, Docs, Fotos, RGB e Record: calmas, sem voz e sem batida, uma diferente para cada um (compostas aqui, sem direitos de ninguém).
# python3 tutorial-musica.py <pdf|docs|fotos|rgb|record> <capitulos.json> <saida.wav>   (capítulos: [[início, duração, título, [cliques]], ...], do render-tutorial.js)
# Tutorial novo ganha um tema novo aqui: outro tom, outro andamento, outro instrumento. O som da tela (sopro na troca de capítulo e clique) é o mesmo em todos.
import json, sys, wave
import numpy as np

SR = 48000
TEMAS = {
    # marimba macia em sol maior
    'pdf': dict(bpm=70, tempos=4, voz='marimba', semente=71, forma='AABAABB', brilho=.9,
                A=[(43, [59, 62, 66, 69]), (40, [59, 62, 64, 67]), (36, [59, 62, 64, 67]), (38, [57, 60, 64, 69])],
                B=[(45, [60, 64, 67, 71]), (47, [59, 62, 66, 69]), (36, [60, 64, 67, 71]), (38, [57, 62, 66, 67])],
                desenhos=[[0, 1.5, 2, 3], [0, 1, 2.5, 3.5], [.5, 1.5, 2.5]], graus=[[0, 2, 1, 3], [3, 1, 2, 0], [1, 3, 2]]),
    # piano com surdina, em três tempos, em ré maior
    'docs': dict(bpm=76, tempos=3, voz='feltro', semente=305, forma='ABACABC', brilho=.6,
                 A=[(38, [57, 61, 66, 69]), (42, [57, 61, 64, 69]), (43, [59, 62, 66, 69]), (45, [57, 62, 64, 69])],
                 B=[(47, [57, 62, 66, 69]), (40, [55, 59, 64, 66]), (43, [59, 62, 67, 71]), (45, [59, 61, 64, 69])],
                 C=[(43, [58, 62, 67, 69]), (42, [57, 62, 66, 69]), (40, [55, 59, 62, 66]), (45, [57, 61, 64, 67])],
                 desenhos=[[0, 1, 2], [0, 1, 1.5, 2], [0, 2]], graus=[[0, 2, 3], [1, 2, 3, 2], [3, 1]]),
    # cordas dedilhadas em lá maior
    'fotos': dict(bpm=64, tempos=4, voz='corda', semente=912, forma='ABAABBA', brilho=1.1,
                  A=[(45, [57, 61, 64, 71]), (42, [57, 61, 64, 68]), (38, [57, 62, 66, 69]), (40, [56, 59, 64, 66])],
                  B=[(47, [59, 62, 66, 69]), (49, [59, 61, 64, 68]), (38, [57, 61, 66, 69]), (40, [57, 59, 64, 68])],
                  desenhos=[[0, .5, 1, 1.5, 2.5], [0, .5, 1.5, 2, 3], [0, 1, 1.5, 2.5]], graus=[[0, 1, 2, 3, 2], [0, 2, 3, 1, 2], [0, 3, 2, 1]]),
    # vibrafone com o pedal solto, em mi bemol maior
    'rgb': dict(bpm=72, tempos=4, voz='vibra', semente=1207, forma='ABCABCA', brilho=.8,
                A=[(39, [58, 62, 65, 70]), (36, [58, 63, 67, 70]), (44, [60, 63, 67, 70]), (46, [60, 65, 68, 72])],
                B=[(43, [58, 62, 65, 70]), (36, [58, 62, 63, 67]), (41, [60, 63, 68, 72]), (46, [58, 63, 65, 68])],
                C=[(44, [60, 63, 67, 72]), (43, [58, 63, 67, 70]), (41, [56, 60, 63, 67]), (46, [58, 62, 65, 68])],
                desenhos=[[0, 1.5, 3], [.5, 1, 2, 3.5], [0, 2, 2.5]], graus=[[1, 3, 2], [0, 1, 3, 2], [3, 1, 2]]),
    # piano elétrico em fá maior, um pouco mais andado
    'record': dict(bpm=80, tempos=4, voz='eletrico', semente=2612, forma='AABCAABC', brilho=.7,
                   A=[(41, [57, 60, 64, 69]), (38, [57, 60, 65, 69]), (46, [57, 62, 65, 69]), (36, [58, 62, 64, 67])],
                   B=[(43, [58, 62, 65, 69]), (45, [55, 60, 64, 67]), (46, [58, 62, 65, 69]), (48, [58, 60, 64, 70])],
                   C=[(38, [57, 62, 65, 72]), (45, [57, 60, 64, 72]), (43, [58, 62, 65, 70]), (36, [57, 60, 65, 67])],
                   desenhos=[[0, 1, 1.5, 3], [.5, 1.5, 2.5, 3], [0, 1.5, 2.5]], graus=[[0, 2, 3, 1], [2, 1, 3, 2], [3, 2, 0]]),
}
T = TEMAS[sys.argv[1]]
caps = json.load(open(sys.argv[2]))
DUR = caps[-1][0] + caps[-1][1] + 1.2
N = int(SR * DUR)
seco, molhado = np.zeros((2, N), np.float32), np.zeros((2, N), np.float32)
rng = np.random.default_rng(T['semente'])
BAT = 60 / T['bpm']; COMP = T['tempos'] * BAT
hz = lambda n: 440 * 2 ** ((n - 69) / 12)


def por(alvo, t, som, g, pan=0.0):
    i = int(t * SR)
    if i >= N or i < 0: return
    som = som[:N - i]
    alvo[0, i:i + len(som)] += som * g * np.cos((pan + 1) * np.pi / 4)
    alvo[1, i:i + len(som)] += som * g * np.sin((pan + 1) * np.pi / 4)


def pad(n, dur):
    m = int((dur + 2.4) * SR); t = np.arange(m, dtype=np.float32) / SR; f = hz(n)
    som = sum(np.sin(2 * np.pi * f * h * (1 + d) * t + rng.uniform(0, 6.28)) / h ** (3 - T['brilho']) for h in (1, 2, 3) for d in (-.0014, .0018))
    env = np.minimum(1, t / 1.7) * np.clip((dur + 2.4 - t) / 2.4, 0, 1)
    return som * (env * env * (3 - 2 * env)) * (1 + .08 * np.sin(2 * np.pi * .16 * t + n))


def marimba(n, forca):
    t = np.arange(int(1.9 * SR), dtype=np.float32) / SR; f = hz(n + 12)
    return (np.sin(2 * np.pi * f * t) * np.exp(-t * 3.4) + .22 * forca * np.sin(2 * np.pi * f * 3.93 * t) * np.exp(-t * 16)) * np.minimum(1, t / .005) * forca


def feltro(n, forca):
    t = np.arange(int(3.6 * SR), dtype=np.float32) / SR; f = hz(n)
    som = sum(np.sin(2 * np.pi * f * h * (1 + .0004 * h * h) * t) / h ** 2.3 * np.exp(-t * (1 + .7 * h)) for h in range(1, 6))
    return som * np.minimum(1, t / .016) * np.clip((3.6 - t) / .4, 0, 1) * forca


def corda(n, forca):
    # corda dedilhada: um punhado de ruído dando voltas, cada vez mais macio
    m = int(2.8 * SR); p = int(round(SR / hz(n))); volta = np.convolve(rng.standard_normal(p + 8), np.ones(9) / 9, 'valid')[:p]; volta -= volta.mean()
    som = np.empty(m + p, np.float32); som[:p] = volta
    for i in range(p, m + p - p, p):
        a = som[i - p:i]; som[i:i + p] = .996 * (.5 * a + .5 * np.concatenate((a[-1:], a[:-1])))
    som = som[:m // p * p]; t = np.arange(len(som)) / SR
    return (som / np.abs(som).max() * np.exp(-t * .9) * np.clip((t[-1] - t) / .5, 0, 1) * forca).astype(np.float32)


def vibra(n, forca):
    # lâmina de metal: quase só a fundamental, com o tremor lento das pás
    t = np.arange(int(3.4 * SR), dtype=np.float32) / SR; f = hz(n + 12)
    som = np.sin(2 * np.pi * f * t) * np.exp(-t * 1.5) + .16 * np.sin(2 * np.pi * f * 4 * t) * np.exp(-t * 5) + .05 * np.sin(2 * np.pi * f * 10 * t) * np.exp(-t * 22)
    return som * (1 + .22 * np.sin(2 * np.pi * 4.6 * t)) * np.minimum(1, t / .007) * np.clip((3.4 - t) / .5, 0, 1) * forca


def eletrico(n, forca):
    # palheta e bobina: a fundamental dobrada pela modulação, que clareia na batida e logo amacia
    t = np.arange(int(3 * SR), dtype=np.float32) / SR; f = hz(n)
    som = np.sin(2 * np.pi * f * t + 1.5 * forca * np.exp(-t * 3.2) * np.sin(2 * np.pi * f * t)) + .1 * np.sin(2 * np.pi * f * 7 * t) * np.exp(-t * 18)
    return som * np.exp(-t * 1.3) * (1 + .12 * np.sin(2 * np.pi * 3.1 * t)) * np.minimum(1, t / .006) * np.clip((3 - t) / .5, 0, 1) * forca


voz = dict(marimba=marimba, feltro=feltro, corda=corda, vibra=vibra, eletrico=eletrico)[T['voz']]
ganho = dict(marimba=.075, feltro=.075, corda=.07, vibra=.06, eletrico=.075)[T['voz']]


def sino(n):
    t = np.arange(int(4 * SR), dtype=np.float32) / SR; f = hz(n)
    return (np.sin(2 * np.pi * f * t) * np.exp(-t * 1.4) + .25 * np.sin(2 * np.pi * f * 2.76 * t) * np.exp(-t * 4)) * np.minimum(1, t / .008)


acordes = [a for parte in T['forma'] for a in T[parte]]
total = int(np.ceil((DUR - 5) / COMP))
for c in range(total):
    t0 = c * COMP; baixo, notas = T['A'][0] if c >= total - 2 else acordes[c % len(acordes)]
    for i, n in enumerate(notas): por(molhado, t0, pad(n, COMP), .046, (i - 1.5) * .45)
    por(seco, t0, pad(baixo, COMP), .08)
    if c < 1 or c >= total - 1: continue
    k = (c // 2 + c // 8) % 3
    for j, (tempo, grau) in enumerate(zip(T['desenhos'][k], T['graus'][k])):
        som = voz(notas[grau] + (12 if j == 2 and c % 8 > 5 else 0), .55 + .25 * rng.random()); t = t0 + tempo * BAT + rng.uniform(-.01, .01)
        por(seco, t, som, ganho, -.3 + .18 * j); por(molhado, t, som, ganho * .8, .3 - .18 * j)
    if c % 6 == 4: por(molhado, t0 + BAT, sino(notas[3] + 12), .02, .5)


def sopro(d):
    m = int(d * SR); x = np.cumsum(rng.standard_normal(m)); x -= np.convolve(x, np.ones(400) / 400, 'same')
    return (x / np.abs(x).max() * np.sin(np.pi * np.arange(m) / m) ** 2).astype(np.float32)


def clique():
    t = np.arange(int(.04 * SR)) / SR
    return (np.sin(2 * np.pi * 1900 * t) * np.exp(-t * 210) * .5 + np.sin(2 * np.pi * 240 * t) * np.exp(-t * 110) * .5).astype(np.float32)


for ini, *_ in caps[1:]: por(molhado, ini + .02, sopro(.8), .03)
for ini, _, _, cl in caps:
    for q in cl: por(seco, ini + q, clique(), .07)

# sala: ruído que some em 3 s, sem os agudos e sem a lama dos graves
m = int(3 * SR); t = np.arange(m) / SR
nfft = 1 << int(np.ceil(np.log2(N + m)))
f = np.fft.rfftfreq(nfft, 1 / SR)
cor = 1 / np.sqrt(1 + (f / 2500) ** 4) * np.clip((f - 90) / 160, 0, 1)
saida = np.zeros((2, N))
for l in range(2):
    ir = rng.standard_normal(m) * np.exp(-t * 2.2) * np.minimum(1, t / .02)
    ir /= np.sqrt(np.sum(ir ** 2))
    saida[l] = seco[l] + molhado[l] * .55 + np.fft.irfft(np.fft.rfft(molhado[l] + seco[l] * .25, nfft) * np.fft.rfft(ir, nfft) * cor, nfft)[:N] * .85
saida *= np.minimum(1, np.arange(N) / (1.2 * SR)) * np.clip((N - np.arange(N)) / (3.5 * SR), 0, 1)
# baixo de propósito: a música acompanha a leitura, não disputa com ela
saida *= .085 / np.sqrt(np.mean(saida ** 2))
saida = np.tanh(saida / .6) * .6
with wave.open(sys.argv[3], 'wb') as w:
    w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR)
    w.writeframes((saida.T * 32767).astype('<i2').tobytes())
