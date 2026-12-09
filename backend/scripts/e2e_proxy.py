"""Loopback proxy that lets a Windows game process reach the throwaway test API
(`manage.py e2e_server`) for a live sign-in check.

    .venv\\Scripts\\python scripts\\e2e_proxy.py     (from accounts/backend/, with e2e_server running)

Only `/api/...` is forwarded (to `E2E_TARGET_HOST`, default `127.0.0.1`, port 8002); the test-only
`/__test__/...` routes stay unreachable through it. Only the method, path, query, Content-Type,
Authorization and body are passed on. Nothing is logged except the ready line.
"""
import http.client
import os
import sys
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

TARGET_HOST = os.environ.get('E2E_TARGET_HOST', '127.0.0.1')
TARGET_PORT = 8002
LISTEN_PORT = int(os.environ.get('E2E_PROXY_PORT', '8003'))


class Proxy(BaseHTTPRequestHandler):
    """Forwards `/api/` requests to the throwaway API and rejects everything else with 404."""

    def log_message(self, *args):  # request lines can carry tokens; stay quiet
        pass

    def _forward(self):
        if not self.path.startswith('/api/'):
            self.send_response(404)
            self.end_headers()
            return
        length = int(self.headers.get('Content-Length') or 0)
        body = self.rfile.read(length) if length else None
        headers = {'Content-Type': self.headers.get('Content-Type', 'application/json')}
        if self.headers.get('Authorization'):
            headers['Authorization'] = self.headers['Authorization']
        try:
            upstream = http.client.HTTPConnection(TARGET_HOST, TARGET_PORT, timeout=15)
            upstream.request(self.command, self.path, body=body, headers=headers)
            answer = upstream.getresponse()
            data = answer.read()
        except OSError:
            self.send_response(502)
            self.end_headers()
            return
        self.send_response(answer.status)
        self.send_header('Content-Type', 'application/json')
        self.send_header('Cache-Control', 'no-store')
        self.send_header('Content-Length', str(len(data)))
        self.end_headers()
        self.wfile.write(data)

    do_GET = do_POST = do_PUT = do_PATCH = do_DELETE = _forward


if __name__ == '__main__':
    server = ThreadingHTTPServer(('127.0.0.1', LISTEN_PORT), Proxy)
    print('Loopback test API proxy ready', file=sys.stderr)
    server.serve_forever()
