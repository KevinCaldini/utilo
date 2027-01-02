#!/usr/bin/env python3
"""Catálogo da Loja (extensoes/catalogo.json).

  catalogo.py
      acerta a versão de cada extensão a partir do <Version> do .csproj dela e imprime "id pasta versao"
      (uma por linha) para o build.sh empacotar.
  catalogo.py --pacotes PASTA [--saida ARQUIVO]
      grava no catálogo o tamanho e o SHA-256 de cada Utilo-<id>-<versao>.zip da pasta. O Utilo só instala o pacote
      que tiver exatamente esse hash, então falta de pacote é erro. --saida grava em outro arquivo e deixa o
      catálogo do repositório como está. --parcial aceita pacote faltando: a extensão já publicada fica como está no
      catálogo, e a que não tem de onde baixar sai dele.
  catalogo.py --conferir PASTA
      não grava nada: falha se algum pacote da pasta faltar ou não for o que está no catálogo.
"""
import argparse, hashlib, json, pathlib, re, sys

root = pathlib.Path(__file__).resolve().parent.parent
cat_path = root / "extensoes" / "catalogo.json"


def save(cat, path):
    path.write_text(json.dumps(cat, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def package(folder, e):
    """(tamanho, sha256) do pacote da versão que está no catálogo, ou None se ele não estiver na pasta."""
    z = folder / f"Utilo-{e['id']}-{e['versao']}.zip"
    if not z.is_file():
        return None
    data = z.read_bytes()
    return len(data), hashlib.sha256(data).hexdigest()


def sync_versions(cat):
    projects = {}
    for proj in (root / "src" / "Addons").glob("*/Utilo.*.csproj"):
        text = proj.read_text(encoding="utf-8")
        name = re.search(r"<AssemblyName>([^<]+)</AssemblyName>", text).group(1)
        ver = re.search(r"<Version>([^<]+)</Version>", text).group(1)
        projects[name + ".dll"] = (proj.parent.name, ver)
    changed = False
    for e in cat["extensoes"]:
        folder, ver = projects[e["assembly"]]
        if e.get("versao") != ver:
            e["versao"] = ver
            # eram do pacote da versão anterior: ficam de fora até o pacote novo existir
            e.pop("tamanho", None)
            e.pop("sha256", None)
            changed = True
        print(e["id"], folder, ver)
    if changed:
        save(cat, cat_path)
        print("catálogo atualizado", file=sys.stderr)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    mode = ap.add_mutually_exclusive_group()
    mode.add_argument("--pacotes", type=pathlib.Path, metavar="PASTA")
    mode.add_argument("--conferir", type=pathlib.Path, metavar="PASTA")
    ap.add_argument("--saida", type=pathlib.Path, metavar="ARQUIVO")
    ap.add_argument("--parcial", action="store_true")
    args = ap.parse_args()
    if args.saida and not args.pacotes:
        ap.error("--saida só vale com --pacotes")
    if args.parcial and not args.saida:
        ap.error("--parcial só vale com --saida")

    cat = json.loads(cat_path.read_text(encoding="utf-8"))
    folder = args.pacotes or args.conferir
    if not folder:
        return sync_versions(cat)

    errors = []
    for e in cat["extensoes"]:
        found = package(folder, e)
        if not found and args.parcial:
            continue
        if not found:
            errors.append(f"{e['id']} {e['versao']}: falta o pacote Utilo-{e['id']}-{e['versao']}.zip")
        elif args.pacotes:
            e["tamanho"], e["sha256"] = found
        elif (e.get("tamanho"), e.get("sha256")) != found:
            errors.append(f"{e['id']} {e['versao']}: o pacote não é o do catálogo (sha256 {found[1]})")
    if errors:
        sys.exit(f"catálogo x {folder}:\n  " + "\n  ".join(errors))
    if args.parcial:
        cat["extensoes"] = [e for e in cat["extensoes"] if e.get("sha256")]
    if args.pacotes:
        save(cat, args.saida or cat_path)


main()
