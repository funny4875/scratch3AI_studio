"""Single-origin Windows LAN deployment for Scratch Workshop."""
import json
import os
from pathlib import Path
import secrets
import sys

ROOT = Path(__file__).resolve().parent
DATA = Path(os.environ.get('SCRATCH_DATA_DIR', str(Path(os.environ['LOCALAPPDATA']) / 'ScratchWorkshopServerData'))).resolve()
DATA.mkdir(parents=True, exist_ok=True)
CONFIG = DATA / 'server.json'
if not CONFIG.exists():
    CONFIG.write_text(json.dumps({'host': '127.0.0.1', 'port': 8080, 'threads': 8, 'behind_https_proxy': False}, indent=2), encoding='utf8')
config = json.loads(CONFIG.read_text(encoding='utf8'))
host = os.environ.get('SCRATCH_HOST', config['host'])
port = int(os.environ.get('SCRATCH_PORT', config['port']))
proxied = bool(config.get('behind_https_proxy', False)) or os.environ.get('SCRATCH_BEHIND_HTTPS_PROXY') == '1'
if proxied and host not in ('127.0.0.1', 'localhost', '::1'):
    raise SystemExit('HTTPS 反向代理模式必須將 host 設為 127.0.0.1。')

secret_path = DATA / 'secret.key'
try:
    with secret_path.open('x', encoding='ascii') as f:
        f.write(secrets.token_urlsafe(48))
except FileExistsError:
    pass
secret = secret_path.read_text(encoding='ascii').strip()
if len(secret) < 32:
    raise SystemExit('金鑰無效；請檢查資料目錄中的 secret.key。')
os.environ['SCRATCH_DATA_DIR'] = str(DATA)
os.environ['APP_SECRET_KEY'] = secret
# This package uses its own SQLite database and local file storage.
for name in ('DATABASE_URL', 'SUPABASE_URL', 'SUPABASE_KEY', 'SUPABASE_BUCKET'):
    os.environ.pop(name, None)
os.chdir(ROOT / 'app')
sys.path.insert(0, str(ROOT / 'app'))
from app import app, db  # noqa: E402
from flask import abort, jsonify, redirect, request, send_from_directory  # noqa: E402
from waitress import serve  # noqa: E402

app.config.update(SESSION_COOKIE_SECURE=proxied, SESSION_COOKIE_HTTPONLY=True, SESSION_COOKIE_SAMESITE='Lax')
if proxied:
    from werkzeug.middleware.proxy_fix import ProxyFix
    app.wsgi_app = ProxyFix(app.wsgi_app, x_for=1, x_proto=1, x_host=1, x_port=1)

@app.before_request
def check_request_origin():
    if request.method in ('POST', 'PUT', 'PATCH', 'DELETE'):
        origin = request.headers.get('Origin')
        if origin and origin != request.host_url.rstrip('/'):
            abort(403)

@app.route('/editor')
def editor_redirect():
    return redirect('/editor/', code=308)

@app.route('/editor/')
def editor_index():
    return send_from_directory(ROOT / 'editor', 'index.html')

@app.route('/editor/<path:filename>')
def editor_file(filename):
    return send_from_directory(ROOT / 'editor', filename)

@app.route('/_health')
def health():
    return jsonify(status='ok', product='scratch-ai-studio', version='0.4.0')

with app.app_context():
    db.create_all()

print('Scratch 創作坊伺服器已啟動。按 Ctrl+C 可停止。', flush=True)
print(f'後端監聽位址: {host}:{port}', flush=True)
print(f'資料目錄: {DATA}', flush=True)
if not proxied:
    print('目前為 HTTP；校內正式使用攝影機或登入前請設定 HTTPS。', flush=True)
# Keep a loopback endpoint available for camera use on the server computer.
# An HTTP LAN IP is not a secure browser context; localhost is.  Do not add
# another binding in proxy mode or when the chosen host already covers it.
options = dict(threads=int(config.get('threads', 8)), max_request_body_size=55 * 1024 * 1024)
if not proxied and host not in ('127.0.0.1', 'localhost', '::1', '0.0.0.0', '*'):
    serve(app, listen=f'{host}:{port} 127.0.0.1:{port}', **options)
else:
    serve(app, host=host, port=port, **options)
