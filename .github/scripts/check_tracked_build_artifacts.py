#!/usr/bin/env python3
"""Impede que artefatos de build .NET voltem ao índice do Git.

Lê o índice com git ls-files -z e procura caminhos com um diretório chamado
bin ou obj em qualquer nível, o mesmo critério de
git ls-files | grep -E '(^|/)(bin|obj)/'. O código de saída é 0 quando nenhum
artefato está versionado, 1 quando há artefatos (os caminhos vão para a saída
de erro) e 2 quando o índice não pode ser lido.
"""

from __future__ import annotations

import argparse
from pathlib import Path
import subprocess
import sys

BUILD_DIRECTORIES = frozenset({"bin", "obj"})


def tracked_paths(repository: Path) -> list[str]:
    result = subprocess.run(
        ["git", "-C", str(repository), "ls-files", "-z"],
        capture_output=True,
        check=False,
    )
    if result.returncode != 0:
        detail = result.stderr.decode("utf-8", errors="replace").strip()
        raise RuntimeError(f"git ls-files falhou em {repository}: {detail}")
    return [path for path in result.stdout.decode("utf-8").split("\0") if path]


def build_directory_root(path: str) -> str | None:
    """Devolve o primeiro diretório bin/ ou obj/ do caminho, ou None."""
    directories = path.split("/")[:-1]
    for depth, directory in enumerate(directories, start=1):
        if directory in BUILD_DIRECTORIES:
            return "/".join(directories[:depth])
    return None


def build_artifact_roots(artifacts: list[str]) -> list[str]:
    return sorted({root for artifact in artifacts if (root := build_directory_root(artifact))})


def report(artifacts: list[str]) -> str:
    lines = [f"{len(artifacts)} artefato(s) de build versionado(s) em bin/ ou obj/:"]
    lines.extend(f"  {artifact}" for artifact in artifacts)
    roots = " ".join(f'"{root}"' for root in build_artifact_roots(artifacts))
    lines.append(f"Remova-os do índice com: git rm -r --cached {roots}")
    lines.append(
        "O .gitignore da raiz ignora backend/**/bin/ e backend/**/obj/; "
        "fora de backend/, ignore bin/ e obj/ no .gitignore do projeto."
    )
    return "\n".join(lines)


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--repository",
        type=Path,
        default=Path("."),
        help="raiz do repositório Git (padrão: diretório atual)",
    )
    arguments = parser.parse_args(argv)

    try:
        paths = tracked_paths(arguments.repository)
    except (OSError, RuntimeError, UnicodeDecodeError) as error:
        print(f"Erro ao ler o índice: {error}", file=sys.stderr)
        return 2

    artifacts = sorted(path for path in paths if build_directory_root(path))
    if artifacts:
        print(report(artifacts), file=sys.stderr)
        return 1
    print("Nenhum artefato de build versionado em bin/ ou obj/.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
