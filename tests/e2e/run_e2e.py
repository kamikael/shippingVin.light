# Scénarios de bout en bout : sprint S3 (commande + paiement, scenarios.py) puis recette S4 du cycle complet
# (scenarios_s4.py). Prépare une API de test et joue les deux.
#
#   python tests/e2e/run_e2e.py           faux Notch Pay local (aucune clé, aucun réseau)
#   python tests/e2e/run_e2e.py --real    vrai bac à sable Notch Pay
#
# Ce que fait le lanceur : compile l'API dans un dossier temporaire, la lance sur le port 5098 avec une base SQLite
# NEUVE (jamais la base de dev), délai du magasin réglé à 1 minute (scénario d'expiration), joue scenarios.py, puis
# arrête tout. Le livreur est simulé dans la base de test tant que l'espace livreur n'existe pas (SHIP-58).
#
# Pour --real, une seule fois :
#   1. clés de TEST (bac à sable) dans les secrets de l'API :
#        dotnet user-secrets set "NotchPay:PublicKey" "pk_test_…" --project api.shippingVin.light
#        dotnet user-secrets set "NotchPay:WebhookHash" "hsk_test_…" --project api.shippingVin.light
#   2. ngrok vers l'API de test :  ngrok http 5098
#   3. webhook déclaré dans le tableau de bord Notch Pay (bac à sable) :
#        https://<adresse-ngrok>/api/v1/payments/webhooks/notchpay
#   Sans ngrok, les scénarios passent quand même mais plus lentement : l'API vérifie les paiements en attente après 2 min.
import os, shutil, sqlite3, subprocess, sys, tempfile, time, urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
API_PROJECT = os.path.join(ROOT, 'api.shippingVin.light')
API_URL, STUB_PORT = 'http://localhost:5098', 5096
REAL = '--real' in sys.argv


def secrets():
    out = subprocess.run(['dotnet', 'user-secrets', 'list', '--project', API_PROJECT], capture_output=True, text=True).stdout
    return dict(line.split(' = ', 1) for line in out.splitlines() if ' = ' in line)


def wait_ready(seconds=120):
    deadline = time.time() + seconds
    while time.time() < deadline:
        try:
            with urllib.request.urlopen(API_URL + '/api/v1/cities', timeout=5) as r:
                if r.status == 200:
                    return
        except Exception:
            time.sleep(2)
    raise SystemExit('L\'API de test ne démarre pas : voir api.log')


def start_api(env, log):
    # Jamais de vraie notification push depuis les tests (Firebase peut être dans les secrets) : envois journalisés.
    return subprocess.Popen(['dotnet', os.path.join(work, 'api', 'api.shippingVin.light.dll'), '--urls', API_URL,
                             '--Firebase:ServiceAccountPath=', '--Firebase:ServiceAccountJson='],
                            cwd=API_PROJECT, env=env, stdout=log, stderr=subprocess.STDOUT)


def stop(process):
    if process and process.poll() is None:
        process.terminate()
        try:
            process.wait(15)
        except subprocess.TimeoutExpired:
            process.kill()


keys = secrets()
if not keys.get('DemoData:Password') or keys.get('DemoData:Enabled', '').lower() != 'true':
    raise SystemExit('Jeu de démo absent : DemoData:Enabled=true et DemoData:Password dans les secrets de l\'API.')
if REAL and not (keys.get('NotchPay:PublicKey') and keys.get('NotchPay:WebhookHash')):
    raise SystemExit('--real : NotchPay:PublicKey et NotchPay:WebhookHash manquent dans les secrets de l\'API (voir l\'en-tête).')

work = tempfile.mkdtemp(prefix='boitexpress-e2e-')
db_path = os.path.join(work, 'e2e.db')
log = open(os.path.join(work, 'api.log'), 'w', encoding='utf-8')
api = stub = None
failed = True
try:
    print('Compilation de l\'API…', flush=True)
    subprocess.run(['dotnet', 'build', API_PROJECT, '-o', os.path.join(work, 'api'), f'-p:IntermediateOutputPath={work}/obj/'],
                   check=True, stdout=subprocess.DEVNULL)

    # Admin de test (page A5) : même mot de passe que le jeu de démo, lu dans les secrets (jamais dans le code).
    env = dict(os.environ, ASPNETCORE_ENVIRONMENT='Development', ConnectionStrings__Sqlite=f'Data Source={db_path}',
               SeedAdmin__Email='admin@e2e.local', SeedAdmin__Password=keys['DemoData:Password'])
    hash_key = keys['NotchPay:WebhookHash'] if REAL else 'hsk_test_e2e'
    if not REAL:
        env.update(NotchPay__PublicKey='pk_test_stub', NotchPay__WebhookHash=hash_key, NotchPay__BaseUrl=f'http://127.0.0.1:{STUB_PORT}')
        stub = subprocess.Popen([sys.executable, '-I', os.path.join(HERE, 'stub_notchpay.py'), str(STUB_PORT)])

    # 1er démarrage : migrations et jeu de démo ; puis délai du magasin à 1 minute (lu au démarrage) et redémarrage.
    api = start_api(env, log)
    wait_ready()
    stop(api)
    with sqlite3.connect(db_path) as c:
        c.execute('update platform_settings set store_acceptance_timeout_minutes = 1')
    api = start_api(env, log)
    wait_ready()

    mode = 'vrai bac à sable Notch Pay' if REAL else 'faux Notch Pay local'
    print(f'Scénarios ({mode})…', flush=True)
    scenario_env = dict(os.environ, E2E_PW=keys['DemoData:Password'], E2E_HASH=hash_key, E2E_REAL='1' if REAL else '0')
    result = subprocess.run([sys.executable, '-I', '-X', 'utf8', os.path.join(HERE, 'scenarios.py'), API_URL,
                             f'http://127.0.0.1:{STUB_PORT}', db_path], env=scenario_env)
    # Recette S4 : cycle complet par l'API seule (aucune écriture en base), push vérifiés dans le journal de l'API.
    print('Recette S4 (cycle complet)…', flush=True)
    log.flush()
    result_s4 = subprocess.run([sys.executable, '-I', '-X', 'utf8', os.path.join(HERE, 'scenarios_s4.py'), API_URL,
                                f'http://127.0.0.1:{STUB_PORT}', db_path, log.name], env=scenario_env)
    failed = result.returncode != 0 or result_s4.returncode != 0
finally:
    stop(api)
    stop(stub)
    log.close()
    if failed:
        print(f'Journal de l\'API de test : {os.path.join(work, "api.log")}')
    else:
        for _ in range(10):  # fichiers encore verrouillés quelques instants après l'arrêt de l'API (Windows)
            shutil.rmtree(work, ignore_errors=True)
            if not os.path.exists(work):
                break
            time.sleep(1)
