# Faux Notch Pay (bac à sable simulé) pour les tests de bout en bout : mêmes routes et formes de réponse que
# https://developer.notchpay.co (POST /payments, POST /payments/{reference}, GET /payments/{reference}).
import json, sys, threading
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

payments = {}
lock = threading.Lock()

class Handler(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def _send(self, code, body):
        data = json.dumps(body).encode()
        self.send_response(code)
        self.send_header('Content-Type', 'application/json')
        self.send_header('Content-Length', str(len(data)))
        self.end_headers()
        self.wfile.write(data)

    def _body(self):
        n = int(self.headers.get('Content-Length') or 0)
        return json.loads(self.rfile.read(n) or b'{}')

    def do_POST(self):
        parts = [p for p in self.path.split('/') if p]
        body = self._body()
        if not self.headers.get('Authorization'):
            return self._send(401, {'message': 'Unauthorized'})
        with lock:
            if parts == ['payments']:
                ref = body['reference']
                payments[ref] = {'reference': ref, 'amount': body['amount'], 'status': 'pending', 'calls': ['create']}
                return self._send(201, {'status': 'Accepted', 'code': 201, 'transaction': payments[ref]})
            if len(parts) == 2 and parts[0] == 'payments' and parts[1] in payments:
                p = payments[parts[1]]
                p['status'] = 'processing'
                p['channel'] = body.get('channel')
                p['calls'].append('process')
                return self._send(202, {'status': 'Accepted', 'code': 202, 'transaction': p})
            if parts[:1] == ['__set'] and len(parts) == 3 and parts[1] in payments:  # pilotage par le script
                payments[parts[1]]['status'] = parts[2]
                return self._send(200, payments[parts[1]])
        self._send(404, {'message': 'Not found'})

    def do_GET(self):
        parts = [p for p in self.path.split('/') if p]
        with lock:
            if len(parts) == 2 and parts[0] == 'payments' and parts[1] in payments:
                return self._send(202, {'status': 'Accepted', 'code': 202, 'transaction': payments[parts[1]]})
            if parts == ['__all']:
                return self._send(200, payments)
        self._send(404, {'message': 'Not found'})

ThreadingHTTPServer(('127.0.0.1', int(sys.argv[1])), Handler).serve_forever()
