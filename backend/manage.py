#!/usr/bin/env python
"""Django's command-line entry point for the Axiom Force accounts API.

Run `python manage.py serve` to start the API (it applies migrations first),
`python manage.py test` for the test suite and `python manage.py cleanup` for one
expired-data cleanup pass. Use the interpreter in `.venv` (see README.md).
"""
import os
import sys


def main():
    """Point Django at the project settings and run the requested command."""
    os.environ.setdefault('DJANGO_SETTINGS_MODULE', 'config.settings')
    from django.core.management import execute_from_command_line
    execute_from_command_line(sys.argv)


if __name__ == '__main__':
    main()
