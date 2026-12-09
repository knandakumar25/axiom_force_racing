"""Keep the racing backend's copy of the shared account code identical to the main game's.

The two backends live in separate repositories, so the account, sign-in, token and save code is
copied, not imported. The main game's `accounts/backend/` is the source of truth. This script
lists the shared files, reports any that differ, and (without `--check`) overwrites the racing
copy from the source.

    python tools/sync_shared.py --check                 # exit 1 and list drift; changes nothing
    python tools/sync_shared.py                         # copy the shared files over
    python tools/sync_shared.py --source <path>         # source backend folder (default: sibling checkout)

Not shared, and never touched here: `accounts/management/commands/serve.py` (racing serves ASGI),
`game/saves.py` and `game/views.py` (racing adds trial rules), `game/racing/`, `game/migrations/0002_*`,
`config/asgi.py`, `requirements.txt`, the READMEs and the racing tests. When a shared file must differ,
change the main game first and sync; if it can only differ in racing, add it to `NOT_SHARED`.
"""
import argparse
import filecmp
import shutil
import sys
from pathlib import Path

#: This backend (`axiom_force_racing/backend`).
HERE = Path(__file__).resolve().parent.parent
#: Where the main game's backend is expected: a sibling checkout of the two repositories.
DEFAULT_SOURCE = HERE.parent.parent / 'axiom_force_unity' / 'accounts' / 'backend'

#: Files and folders (relative to the backend root) that must match the source.
SHARED = ['manage.py', 'accounts', 'config/__init__.py', 'config/settings.py', 'config/urls.py',
          'config/wsgi.py', 'config/e2e_settings.py', 'config/e2e_urls.py', 'game/__init__.py',
          'game/apps.py', 'game/models.py', 'game/urls.py', 'game/migrations/0001_initial.py',
          'game/migrations/__init__.py', 'game/tests/__init__.py', 'game/tests/test_saves.py']
#: Shared paths that racing deliberately keeps its own version of.
NOT_SHARED = {'accounts/management/commands/serve.py'}


def shared_files(root):
    """Every shared file under `root` as a sorted list of relative POSIX paths (no caches)."""
    found = set()
    for entry in SHARED:
        path = root / entry
        if path.is_dir():
            found.update(p.relative_to(root).as_posix() for p in path.rglob('*')
                         if p.is_file() and '__pycache__' not in p.parts)
        elif path.is_file():
            found.add(entry)
    return sorted(found - NOT_SHARED)


def main():
    """Compare (and optionally copy) the shared files; returns the process exit code."""
    parser = argparse.ArgumentParser(description=__doc__.split('\n')[0])
    parser.add_argument('--check', action='store_true', help='only report drift; exit 1 if any')
    parser.add_argument('--source', type=Path, default=DEFAULT_SOURCE, help="main game's accounts/backend folder")
    args = parser.parse_args()
    source = args.source.resolve()
    if not (source / 'manage.py').is_file():
        print(f'Source backend not found at {source}. Check out axiom_force_unity beside this repo or pass --source.')
        return 2
    drift = [rel for rel in shared_files(source)
             if not (HERE / rel).is_file() or not filecmp.cmp(source / rel, HERE / rel, shallow=False)]
    for rel in drift:
        print(('would update ' if args.check else 'updating ') + rel)
        if not args.check:
            (HERE / rel).parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(source / rel, HERE / rel)
    print(f'{len(drift)} of {len(shared_files(source))} shared files differ from the main game.')
    return 1 if (drift and args.check) else 0


if __name__ == '__main__':
    sys.exit(main())
