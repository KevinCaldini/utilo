#!/usr/bin/env python3
"""Faz o piano do Utilo Synth (src/Addons/Synth/Assets/utilo-piano.sf2) a partir do FluidR3 GM (licença MIT).

Uso: python3 tools/piano/enxugar.py FluidR3_GM.sf2 saida.sf2
     python3 tools/piano/enxugar.py FluidR3_GM.sf2 --tamanhos

O FluidR3 inteiro tem 148 MB. Aqui ficam só os instrumentos de TIMBRES, com as amostras deles, e nada é regravado: as mesmas zonas, os
mesmos laços e os mesmos envelopes. Onde baixar: pacote fluid-soundfont-gm do Debian ou do Ubuntu
(SHA-256 do .sf2 em ORIGEM, conferido antes de começar).
"""
import hashlib, struct, sys

ORIGEM = "74594e8f4250680adf590507a306655a299935343583256f3b722c48a1bc1cb0"
# (programa no FluidR3, nome no arquivo novo): a ordem é a do seletor do Modo avançado
TIMBRES = [(0, "Piano de cauda"), (1, "Piano brilhante"), (4, "Piano eletrico"), (16, "Orgao"), (11, "Vibrafone"), (24, "Violao de nylon"), (89, "Pad")]


def pedacos(b, p, e):
    while p + 8 <= e:
        i, n = b[p:p + 4], struct.unpack_from("<I", b, p + 4)[0]
        if i in (b"RIFF", b"LIST"):
            yield from pedacos(b, p + 12, p + 8 + n)
        else:
            yield i, b[p + 8:p + 8 + n]
        p += 8 + n + (n & 1)


def linhas(b, f):
    return [list(x) for x in struct.iter_unpack(f, b)]


def pedaco(nome, dados):
    return nome + struct.pack("<I", len(dados)) + dados + (b"\0" if len(dados) & 1 else b"")


def lista(nome, *dentro):
    d = nome + b"".join(dentro)
    return b"LIST" + struct.pack("<I", len(d)) + d


class Fonte:
    def __init__(self, bruto):
        c = dict(pedacos(bruto, 0, len(bruto)))
        self.smpl = c[b"smpl"]
        self.phdr = linhas(c[b"phdr"], "<20sHHHIII")
        self.pbag, self.pmod, self.pgen = linhas(c[b"pbag"], "<HH"), linhas(c[b"pmod"], "<HHhHH"), linhas(c[b"pgen"], "<HH")
        self.inst = linhas(c[b"inst"], "<20sH")
        self.ibag, self.imod, self.igen = linhas(c[b"ibag"], "<HH"), linhas(c[b"imod"], "<HHhHH"), linhas(c[b"igen"], "<HH")
        self.shdr = linhas(c[b"shdr"], "<20sIIIIIBbHH")

    def programa(self, n):
        return next(i for i, p in enumerate(self.phdr[:-1]) if p[1] == n and p[2] == 0)

    def instrumentos(self, i):
        g = range(self.pbag[self.phdr[i][3]][0], self.pbag[self.phdr[i + 1][3]][0])
        return [self.pgen[k][1] for k in g if self.pgen[k][0] == 41]

    def amostras(self, i):
        g = range(self.ibag[self.inst[i][1]][0], self.ibag[self.inst[i + 1][1]][0])
        return [self.igen[k][1] for k in g if self.igen[k][0] == 53]


def enxugar(f):
    ph, pb, pm, pg, ins, ib, im, ig, sh = [], [], [], [], [], [], [], [], []
    som = bytearray()
    novo_inst, novo_som = {}, {}

    def amostra(k):
        if k in novo_som:
            return novo_som[k]
        n, ini, fim, l0, l1, taxa, tom, corr, par, tipo = f.shdr[k]
        d = len(som) // 2 - ini
        som.extend(f.smpl[ini * 2:fim * 2]); som.extend(bytes(46 * 2))       # os 46 zeros que o formato pede depois de cada amostra
        novo_som[k] = len(sh)
        sh.append([n, ini + d, fim + d, l0 + d, l1 + d, taxa, tom, corr, par, tipo])
        return novo_som[k]

    def bolsas(de, ate, bag, mod, gen, nb, nm, ng, liga, troca):
        for b in range(de, ate):
            nb.append([len(ng), len(nm)])
            for o, v in gen[bag[b][0]:bag[b + 1][0]]:
                ng.append([o, troca(v) if o == liga else v])
            nm.extend(mod[bag[b][1]:bag[b + 1][1]])

    def instrumento(k):
        if k not in novo_inst:
            novo_inst[k] = len(novo_inst)
            ordem.append(k)
        return novo_inst[k]

    ordem = []
    for i, (prog, nome) in enumerate(TIMBRES):
        k = f.programa(prog)
        ph.append([nome.encode("latin1"), i, 0, len(pb), 0, 0, 0])
        bolsas(f.phdr[k][3], f.phdr[k + 1][3], f.pbag, f.pmod, f.pgen, pb, pm, pg, 41, instrumento)
    for k in ordem:
        ins.append([f.inst[k][0], len(ib)])
        bolsas(f.inst[k][1], f.inst[k + 1][1], f.ibag, f.imod, f.igen, ib, im, ig, 53, amostra)
    # o par estéreo de cada amostra, no número novo; par que ficou de fora vira mono
    for s in sh:
        if s[9] in (2, 4) and s[8] in novo_som:
            s[8] = novo_som[s[8]]
        else:
            s[8], s[9] = 0, 1
    # a linha final de cada tabela
    ph.append([b"EOP", 0, 0, len(pb), 0, 0, 0]); pb.append([len(pg), len(pm)]); pm.append([0] * 5); pg.append([0, 0])
    ins.append([b"EOI", len(ib)]); ib.append([len(ig), len(im)]); im.append([0] * 5); ig.append([0, 0])
    sh.append([b"EOS"] + [0] * 9)

    def junta(fmt, t):
        return b"".join(struct.pack(fmt, *x) for x in t)

    info = lista(b"INFO", pedaco(b"ifil", struct.pack("<HH", 2, 1)), pedaco(b"isng", b"EMU8000\0"), pedaco(b"INAM", b"Utilo Piano\0"),
                 pedaco(b"ICOP", b"FluidR3 GM (c) 2000-2002, 2008 Frank Wen. MIT License.\0\0"))
    dados = lista(b"sdta", pedaco(b"smpl", bytes(som)))
    pdta = lista(b"pdta", pedaco(b"phdr", junta("<20sHHHIII", ph)), pedaco(b"pbag", junta("<HH", pb)), pedaco(b"pmod", junta("<HHhHH", pm)),
                 pedaco(b"pgen", junta("<HH", pg)), pedaco(b"inst", junta("<20sH", ins)), pedaco(b"ibag", junta("<HH", ib)),
                 pedaco(b"imod", junta("<HHhHH", im)), pedaco(b"igen", junta("<HH", ig)), pedaco(b"shdr", junta("<20sIIIIIBbHH", sh)))
    r = b"sfbk" + info + dados + pdta
    return b"RIFF" + struct.pack("<I", len(r)) + r


def main():
    bruto = open(sys.argv[1], "rb").read()
    sha = hashlib.sha256(bruto).hexdigest()
    if sha != ORIGEM:
        sys.exit("não é o FluidR3 GM esperado: " + sha)
    f = Fonte(bruto)
    if sys.argv[2] == "--tamanhos":
        for i, p in enumerate(f.phdr[:-1]):
            if p[2] == 0:
                s = {a for k in f.instrumentos(i) for a in f.amostras(k)}
                print(p[1], p[0].split(b"\0")[0].decode("latin1"), len(s), "amostras", sum(f.shdr[a][2] - f.shdr[a][1] for a in s) * 2 // 1024, "KB")
        return
    r = enxugar(f)
    open(sys.argv[2], "wb").write(r)
    print(sys.argv[2], len(r), "bytes", hashlib.sha256(r).hexdigest())


main()
