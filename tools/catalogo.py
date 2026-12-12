#!/usr/bin/env python3
"""Acerta a versão de cada extensão em extensoes/catalogo.json a partir do <Version> do .csproj dela
e imprime "id pasta versao" (uma por linha) para o build.sh empacotar."""
import json, re, sys, pathlib

root = pathlib.Path(__file__).resolve().parent.parent
cat_path = root / "extensoes" / "catalogo.json"
cat = json.loads(cat_path.read_text(encoding="utf-8"))
projects = {}
for proj in (root / "src" / "Addons").glob("*/Utilo.*.csproj"):
    text = proj.read_text(encoding="utf-8")
    name = re.search(r"<AssemblyName>([^<]+)</AssemblyName>", text).group(1)
    ver = re.search(r"<Version>([^<]+)</Version>", text).group(1)
    projects[name + ".dll"] = (proj.parent.name, ver)

changed = False
# --tamanhos <pasta>: grava o peso de cada Utilo-<id>.zip no catálogo (a Loja mostra "7 MB" ao lado do botão)
if len(sys.argv) > 2 and sys.argv[1] == "--tamanhos":
    folder = pathlib.Path(sys.argv[2])
    for e in cat["extensoes"]:
        z = folder / f"Utilo-{e['id']}.zip"
        if z.exists() and e.get("tamanho") != z.stat().st_size:
            e["tamanho"] = z.stat().st_size
            changed = True
    if changed:
        cat_path.write_text(json.dumps(cat, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    sys.exit(0)

for e in cat["extensoes"]:
    folder, ver = projects[e["assembly"]]
    if e.get("versao") != ver:
        e["versao"] = ver
        changed = True
    print(e["id"], folder, ver)

if changed:
    cat_path.write_text(json.dumps(cat, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print("catálogo atualizado", file=sys.stderr)
