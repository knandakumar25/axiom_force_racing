"""Country data (the REST Countries dataset, 250 entries), loaded once per process.

Only the common English name (`name.common`) is stored on accounts: the website's account page
offers `<option value={c.name.common}>`, and onboarding accepts that vocabulary and nothing else.
"""
import json
from pathlib import Path

_FILE = Path(__file__).resolve().parent / 'data' / 'countries.json'
_cache = {}


def load_countries():
    """The full dataset (the website's account page needs `idd` dial codes)."""
    if 'full' not in _cache:
        _cache['full'] = json.loads(_FILE.read_text(encoding='utf-8'))
    return _cache['full']


def country_common_names():
    """The accepted `name.common` values."""
    if 'names' not in _cache:
        _cache['names'] = {c['name']['common'] for c in load_countries() if (c.get('name') or {}).get('common')}
    return _cache['names']


def basic_countries():
    """The small list for onboarding: `cca3`, `name.common` and `flag` only."""
    if 'basic' not in _cache:
        _cache['basic'] = [{'cca3': c.get('cca3') or '', 'name': {'common': c['name']['common']},
                            'flag': c.get('flag') or ''}
                           for c in load_countries() if (c.get('name') or {}).get('common')]
    return _cache['basic']
