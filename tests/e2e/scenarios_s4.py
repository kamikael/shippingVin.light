# Recette du sprint S4 (cycle complet commande → livrée) : client, magasin, deux livreurs et back-office joués en HTTP,
# SANS aucune écriture dans la base (critère S4). À lancer avec run_e2e.py, après scenarios.py (même API de test).
# Notifications push : chaque compte enregistre un faux appareil ; l'API de test n'a pas Firebase, elle journalise
# chaque envoi (« Titre » vers N appareil(s)) dans api.log, qu'on lit pour vérifier les push de chaque étape.
# Variables : E2E_PW (mot de passe démo), E2E_HASH (clé de hachage des webhooks), E2E_REAL=1 (vrai bac à sable).
import hashlib, hmac, json, os, re, sys, threading, time, urllib.request, urllib.error, uuid

API, STUB, DB, LOG = sys.argv[1], sys.argv[2], sys.argv[3], sys.argv[4]
PW = os.environ['E2E_PW']
HASH = os.environ['E2E_HASH'].encode()
REAL = os.environ.get('E2E_REAL') == '1'
SUCCESS_PHONE = '670000000'  # numéro de test Notch Pay (MTN) : succès
PUSH_DELAY = 10  # critère : notification reçue en moins de 10 s
results, push_gaps = [], []


def call(method, path, token=None, body=None, raw=None, headers=None):
    data = raw if raw is not None else (json.dumps(body).encode() if body is not None else None)
    req = urllib.request.Request(API + '/api/v1/' + path, data=data, method=method)
    req.add_header('Content-Type', 'application/json')
    if token:
        req.add_header('Authorization', 'Bearer ' + token)
    for k, v in (headers or {}).items():
        req.add_header(k, v)
    try:
        with urllib.request.urlopen(req, timeout=60) as r:
            text = r.read().decode()
            return r.status, (json.loads(text) if text else None)
    except urllib.error.HTTPError as e:
        text = e.read().decode()
        try:
            return e.code, json.loads(text)
        except Exception:
            return e.code, text


def ok(cond, msg):
    if not cond:
        raise AssertionError(msg)


def login(identifier):
    s, r = call('POST', 'auth/login', body={'identifier': identifier, 'password': PW})
    ok(s == 200, f'connexion {identifier} : {s} {r}')
    return r['accessToken']


def device(token, role):
    """Faux appareil Android du compte (jeton FCM unique) : les push qui lui sont destinés apparaissent dans api.log."""
    s, r = call('POST', 'devices', token, {'fcmToken': f'e2e-{role}-{uuid.uuid4().hex}', 'platform': 'Android', 'appVersion': 'e2e'})
    ok(s == 204, f'appareil {role} : {s} {r}')


def get(ref):
    s, r = call('GET', f'orders/{ref}', client)
    ok(s == 200, f'lecture {ref} : {s}')
    return r


def admin_order(ref):
    s, r = call('GET', f'admin/orders/{ref}', admin)
    ok(s == 200, f'A4 {ref} : {s} {r}')
    return r


def admin_driver(name):
    s, r = call('GET', f'admin/drivers?search={urllib.request.quote(name)}', admin)
    ok(s == 200 and r['page']['items'], f'A3 {name} : {s} {r}')
    return r['page']['items'][0]


def webhook(ref, status, amount):
    body = json.dumps({'id': 'evt_' + uuid.uuid4().hex, 'type': f'payment.{status}',
                       'data': {'reference': ref, 'status': status, 'amount': amount}}).encode()
    sig = hmac.new(HASH, body, hashlib.sha256).hexdigest()
    s, _ = call('POST', 'payments/webhooks/notchpay', raw=body, headers={'X-Notch-Signature': sig})
    return s


def log_size():
    return os.path.getsize(LOG)


def pushes_since(mark):
    """Titres des push envoyés (à au moins un appareil) depuis la position `mark` du journal de l'API."""
    # Console de l'API redirigée dans un fichier : page de code OEM sous Windows (cp850), UTF-8 ailleurs.
    with open(LOG, encoding='oem' if sys.platform == 'win32' else 'utf-8', errors='replace') as f:
        f.seek(mark)
        text = f.read()
    return [t for t, n in re.findall(r'« (.+?) » vers (\d+) appareil', text) if int(n) > 0]


def step(label, action, expected):
    """Joue une étape et vérifie que ses push partent en moins de 10 s. `expected` : titres attendus, ou None si l'étape
    doit prévenir quelqu'un sans titre imposé (aucun push existant). Un push manquant est noté, sans arrêter le cycle."""
    mark = log_size()
    result = action()
    deadline = time.time() + PUSH_DELAY
    while True:
        sent = pushes_since(mark)
        missing = [t for t in expected if t not in sent] if expected is not None else ([] if sent else ['(aucun)'])
        if not missing or time.time() > deadline:
            break
        time.sleep(0.5)
    if missing:
        push_gaps.append(f'{label} : {", ".join(missing)}')
    return result


def scenario(name):
    def wrap(fn):
        def run():
            try:
                results.append((name, 'OK', fn() or ''))
            except Exception as e:
                results.append((name, 'KO', f'{type(e).__name__}: {e}'))
        return run
    return wrap


def place(method, qty=1, pid=None):
    s, o = call('POST', 'orders', client, {'storeId': store_id, 'lines': [{'productId': pid or P1, 'quantity': qty}],
                                           'paymentMethod': method,
                                           'delivery': {'latitude': None, 'longitude': None, 'landmark': 'Akwa, face pharmacie',
                                                        'phone': '690000099'}})
    ok(s == 201, f'commande : {s} {o}')
    return o


def accept_by_store(ref):
    s, r = call('POST', f'store/orders/{ref}/accept', store)
    ok(s == 204, f'acceptation magasin : {s} {r}')


def accept_by_driver(ref, token):
    s, m = call('POST', f'driver/me/missions/{ref}/accept', token)
    ok(s == 200, f'acceptation livreur : {s} {m}')
    return m['mission']


def pay(ref, total):
    s, p = call('POST', f'orders/{ref}/pay', client, {'phoneNumber': SUCCESS_PHONE})
    ok(s == 200 and p['status'] == 'AwaitingConfirmation', f'paiement lancé : {s} {p}')
    if not REAL:
        ok(webhook(p['reference'], 'complete', total) == 200, 'webhook « complete » refusé')
        return
    deadline = time.time() + 240
    while time.time() < deadline and get(ref)['paymentStatus'] != 'Paid':
        time.sleep(5)


def ready(ref):
    s, r = call('POST', f'store/orders/{ref}/ready', store)
    ok(s == 204, f'« prête » : {s} {r}')


def pickup(ref, token):
    s, m = call('POST', f'driver/me/missions/{ref}/pickup', token)
    ok(s == 200 and m['mission']['orderStatus'] == 'InDelivery', f'récupération : {s} {m}')


def deliver(ref, token, cash=None):
    body = {'idVerified': True, 'idDocument': 'NationalIdCard', 'cashCollected': cash is not None, 'amountReceived': cash}
    return call('POST', f'driver/me/missions/{ref}/deliver', token, body)


def to_the_door(method, label):
    """Commande → magasin accepte → livreur 1 accepte → (paiement) → préparation → prête → récupérée → en route."""
    o = step(f'{label} commande', lambda: place(method), ['Nouvelle commande'])
    ref, total = o['reference'], o['total']
    momo = method != 'CashOnDelivery'
    step(f'{label} magasin accepte', lambda: accept_by_store(ref), ['Commande acceptée', 'Nouvelle mission'])
    m = step(f'{label} livreur accepte', lambda: accept_by_driver(ref, driver1), ['Payez maintenant'] if momo else ['Livreur trouvé'])
    ok(m['orderStatus'] == ('AwaitingPayment' if momo else 'Preparing'), f'après le livreur : {m["orderStatus"]}')
    if momo:
        step(f'{label} paiement', lambda: pay(ref, total), ['Paiement confirmé', 'Paiement reçu'])
        o = get(ref)
        ok(o['status'] == 'Preparing' and o['paymentStatus'] == 'Paid', f'après paiement : {o["status"]} {o["paymentStatus"]}')
    step(f'{label} prête', lambda: ready(ref), ['Commande prête'])
    ok(get(ref)['status'] == 'ReadyForPickup', 'pas « prête »')
    step(f'{label} remise au livreur', lambda: pickup(ref, driver1), ['Commande en route'])
    return ref, total


# ---------------- Préparation (aucune écriture en base) ----------------
admin = login('admin@e2e.local')
store = login('plateau@demo.boitexpress.cm')
client = login('client@demo.boitexpress.cm')
driver1 = login('livreur@demo.boitexpress.cm')   # Paul Mbarga, Douala
driver2 = login('livreur2@demo.boitexpress.cm')  # Jean Etoa, Douala
for token, role in ((client, 'client'), (store, 'magasin'), (driver1, 'livreur1'), (driver2, 'livreur2')):
    device(token, role)
for token in (driver1, driver2):
    s, r = call('PUT', 'driver/me/availability', token, {'isAvailable': True})
    ok(s == 200 and r['isAvailable'], f'disponibilité : {s} {r}')
s, me = call('GET', 'store/me', store)
store_id = me['id']
s, products = call('GET', 'store/me/products?pageSize=50', store)
items = products['items'] if isinstance(products, dict) and 'items' in products else products
pids = [p['id'] for p in items if p.get('stock', 0) >= 5 and p.get('isActive', True)]
ok(pids, 'aucun produit en stock au magasin de démo')
P1 = pids[0]


@scenario('S4-1. Mobile Money : commande → … → Livrée')
def s1():
    ref, total = to_the_door('MtnMobileMoney', 'MoMo')
    s, r = call('POST', f'driver/me/missions/{ref}/deliver', driver1, {'idVerified': False, 'idDocument': None})
    ok(s == 400, f'remise sans pièce acceptée : {s} {r}')
    s, m = step('MoMo remise', lambda: deliver(ref, driver1), ['Commande livrée'])
    ok(s == 200 and m['mission']['orderStatus'] == 'Delivered', f'remise : {s} {m}')
    a = admin_order(ref)
    ok(a['order']['status'] == 'Delivered' and a['order']['paymentStatus'] == 'Paid', f'A4 : {a["order"]}')
    return f'{ref} : Placée → acceptée → livreur → payée → préparée → prête → en route → Livrée (pièce vérifiée) ; A4 « Livrée, payée »'


@scenario('S4-2. Paiement à la livraison : espèces « à reverser » en A3')
def s2():
    before = admin_driver('Paul Mbarga')['cashToRemit']
    ref, total = to_the_door('CashOnDelivery', 'Espèces')
    s, r = deliver(ref, driver1, cash=total - 100)
    ok(s == 400 and r.get('code') == 'cash_amount_mismatch', f'montant faux accepté : {s} {r}')
    s, m = step('Espèces remise', lambda: deliver(ref, driver1, cash=total), ['Commande livrée'])
    ok(s == 200 and m['mission']['orderStatus'] == 'Delivered', f'remise : {s} {m}')
    after = admin_driver('Paul Mbarga')['cashToRemit']
    ok(after == before + total, f'A3 « à reverser » : {before} puis {after} (commande {total})')
    return f'{ref} : Livrée sans paiement en ligne ; A3 « à reverser » {int(before)} → {int(after)} F (+{int(total)})'


@scenario('S4-3. Remise refusée (âge non prouvé) : Échouée, signalement, remboursement')
def s3():
    ref, total = to_the_door('MtnMobileMoney', 'Échec')
    s, m = step('Échec signalé', lambda: call('POST', f'driver/me/missions/{ref}/fail', driver1, {'reason': 'AgeNotProven'}),
                ['Livraison impossible', 'Livraison échouée'])
    ok(s == 200 and m['mission']['orderStatus'] == 'DeliveryFailed', f'échec : {s} {m}')
    s, page = call('GET', 'admin/customers/reports', admin)
    ok(s == 200 and any(i['orderReference'] == ref and i['type'] == 'AgeRefusedAtDelivery' for i in page['items']),
       f'signalement absent de A5 : {s}')
    payment = next(p for p in admin_order(ref)['payments'] if p['status'] == 'RefundPending')
    s, r = call('GET', 'admin/orders?filter=ToRefund', admin)
    ok(s == 200 and any(i['reference'] == ref for i in r['page']['items']), 'absente de « À rembourser » (A4)')
    s, a = step('Échec remboursé', lambda: call('POST', f'admin/payments/{payment["id"]}/refund', admin), ['Remboursement effectué'])
    ok(s == 200 and any(p['status'] == 'Refunded' for p in a['payments']), f'« Marquer comme remboursée » : {s} {a}')
    return f'{ref} : Échouée, signalement en A5, paiement « à rembourser » en A4 puis « remboursé »'


@scenario('S4-4. Deux livreurs acceptent la même mission')
def s4():
    o = place('CashOnDelivery')
    ref = o['reference']
    accept_by_store(ref)
    for token in (driver1, driver2):
        s, r = call('GET', 'driver/me/missions', token)
        ok(any(m['reference'] == ref for m in r['offered']), 'mission non proposée aux deux livreurs')
    out, barrier = {}, threading.Barrier(2)

    def take(name, token):
        barrier.wait()
        out[name] = call('POST', f'driver/me/missions/{ref}/accept', token)

    threads = [threading.Thread(target=take, args=a) for a in (('livreur 1', driver1), ('livreur 2', driver2))]
    [t.start() for t in threads]
    [t.join() for t in threads]
    codes = sorted(v[0] for v in out.values())
    ok(codes == [200, 409], f'réponses : {codes} {out}')
    loser = next(n for n, v in out.items() if v[0] == 409)
    ok(out[loser][1].get('code') == 'mission_taken', f'code : {out[loser][1]}')
    s, r = call('GET', 'driver/me/missions', driver2 if loser == 'livreur 2' else driver1)
    ok(not any(m['reference'] == ref for m in r['offered']), 'mission encore proposée au perdant')
    winner = driver1 if loser == 'livreur 2' else driver2
    pickup(ref, winner)  # libère le gagnant pour la suite
    s, _ = deliver(ref, winner, cash=o['total'])
    ok(s == 200, f'remise du gagnant : {s}')
    return f'{ref} : une acceptation (200), l\'autre « mission_taken » (409), mission retirée chez le perdant'


@scenario('S4-5. Livreur abandonne avant récupération : mission reproposée')
def s5():
    o = place('CashOnDelivery')
    ref = o['reference']
    accept_by_store(ref)
    accept_by_driver(ref, driver1)
    s, r = step('Abandon', lambda: call('POST', f'driver/me/missions/{ref}/abandon', driver1, {'reason': 'VehicleBreakdown'}),
                ['Changement de livreur', 'Livreur remplacé', 'Nouvelle mission'])
    ok(s == 200 and r['mission']['deliveryStatus'] == 'Abandoned', f'abandon : {s} {r}')
    status = get(ref)['status']
    ok(status == 'Preparing', f'la commande a changé d\'état : {status}')
    s, offered = call('GET', 'driver/me/missions', driver2)
    ok(any(m['reference'] == ref for m in offered['offered']), 'non reproposée au livreur 2')
    s, r = call('POST', f'driver/me/missions/{ref}/accept', driver1)
    ok(s == 409 and r.get('code') == 'mission_abandoned', f'reprise par le livreur 1 : {s} {r}')
    m = step('Reprise', lambda: accept_by_driver(ref, driver2), ['Nouveau livreur'])
    ok(m['orderStatus'] == 'Preparing', f'après reprise : {m["orderStatus"]}')
    pickup(ref, driver2)
    s, _ = deliver(ref, driver2, cash=o['total'])
    ok(s == 200, f'remise par le livreur 2 : {s}')
    return f'{ref} : abandonnée (panne), reste « En préparation », reproposée, reprise et livrée par le livreur 2'


@scenario('S4-6. Coupure réseau du livreur pendant la remise')
def s6():
    before = admin_driver('Paul Mbarga')
    ref, total = to_the_door('CashOnDelivery', 'Coupure')
    s, _ = step('Coupure remise', lambda: deliver(ref, driver1, cash=total), ['Commande livrée'])
    ok(s == 200, f'1re remise : {s}')  # la réponse « se perd » : l'app la renvoie au retour du réseau
    mark = log_size()
    resent, r = deliver(ref, driver1, cash=total)
    ok(400 <= resent < 500, f'2e remise : {resent} {r}')
    s, m = call('GET', f'driver/me/missions/{ref}', driver1)
    ok(s == 200 and m['mission']['orderStatus'] == 'Delivered', f'mission relue : {s} {m}')  # l'app la compte comme envoyée
    after = admin_driver('Paul Mbarga')
    ok(after['cashToRemit'] == before['cashToRemit'] + total, f'espèces comptées deux fois : {before["cashToRemit"]} → {after["cashToRemit"]}')
    ok(after['deliveriesCount'] == before['deliveriesCount'] + 1, f'livraisons : {before["deliveriesCount"]} → {after["deliveriesCount"]}')
    time.sleep(2)
    ok('Commande livrée' not in pushes_since(mark), '« Commande livrée » envoyé deux fois')
    return f'{ref} : remise renvoyée → refusée ({resent}) sans effet ; mission « Livrée », espèces et compteur comptés une fois'


@scenario('S4-7. Push à chaque étape (< 10 s)')
def s7():
    ok(not push_gaps, 'push manquants ou en retard — ' + ' ; '.join(push_gaps))
    return 'client, magasin et livreurs prévenus à chaque étape en moins de 10 s (envoi côté API)'


for run in (s1, s2, s3, s4, s5, s6, s7):
    run()

for name, state, detail in results:
    print(f'{state} | {name} | {detail}')

sys.exit(0 if all(state == 'OK' for _, state, _ in results) else 1)
