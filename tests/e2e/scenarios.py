# Scénarios de bout en bout du sprint S3 (commande + paiement), joués en HTTP contre une API locale sur une base de test.
# À lancer avec run_e2e.py (qui prépare l'API et la base). Variables : E2E_PW (mot de passe démo), E2E_HASH (clé de
# hachage des webhooks), E2E_REAL=1 pour le vrai bac à sable Notch Pay (résultats envoyés par Notch Pay, pas simulés).
import hashlib, hmac, json, os, random, sqlite3, sys, threading, time, urllib.request, urllib.error, uuid
from datetime import datetime, timezone

API, STUB, DB = sys.argv[1], sys.argv[2], sys.argv[3]
PW = os.environ['E2E_PW']
HASH = os.environ['E2E_HASH'].encode()
REAL = os.environ.get('E2E_REAL') == '1'
SUCCESS_PHONE, REFUSED_PHONE = '670000000', '670000001'  # numéros de test Notch Pay (MTN) : succès, solde insuffisant
results = []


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
    return r['accessToken'], r['user']['id']


def register(name):
    n = random.randint(1000000, 9999999)
    s, r = call('POST', 'auth/register', body={'fullName': name, 'phoneNumber': f'+23767{n}', 'email': f'e2e{n}@test.local',
                                               'dateOfBirth': '1990-01-01', 'password': PW, 'acceptTerms': True})
    ok(s in (200, 201), f'inscription {name} : {s} {r}')
    return r['accessToken'], r['user']['id']


def register_driver(name):
    """« Devenir livreur » par l'API, puis validé et disponible dans la base de test (validation admin : page A3)."""
    s, cities = call('GET', 'cities')
    douala = next(c['id'] for c in cities if c['name'] == 'Douala')
    n = random.randint(1000000, 9999999)
    s, r = call('POST', 'driver/register', body={'fullName': name, 'phoneNumber': f'+23769{n}', 'email': f'livreur{n}@test.local',
                                                 'dateOfBirth': '1990-01-01', 'password': PW, 'cityId': douala, 'vehicle': 'Motorbike',
                                                 'acceptTerms': True})
    ok(s == 201, f'inscription livreur : {s} {r}')
    s, me = call('GET', 'driver/me', r['accessToken'])
    ok(s == 200 and me['status'] == 'Pending', f'profil livreur : {s} {me}')
    with db() as c:  # validation par l'admin (page A3) et passage « disponible »
        c.execute('update drivers set status = 2, is_available = 1 where upper(id) = upper(?)', (me['id'],))
    return me['id'], r['accessToken']


def db():
    c = sqlite3.connect(DB, timeout=30)
    c.row_factory = sqlite3.Row
    return c


def stock(pid):
    s, r = call('GET', f'catalog/products/{pid}')
    ok(s == 200, f'fiche produit {s}')
    return r['stock']


def order(token, store_id, pid, qty, method):
    s, r = call('POST', 'orders', token, {'storeId': store_id, 'lines': [{'productId': pid, 'quantity': qty}], 'paymentMethod': method,
                                          'delivery': {'latitude': None, 'longitude': None, 'landmark': None, 'phone': '690000099'}})
    return s, r


def get(token, ref):
    s, r = call('GET', f'orders/{ref}', token)
    ok(s == 200, f'lecture {ref} : {s}')
    return r


def driver_accepts(ref, driver_id, momo):
    """Le livreur de test accepte la mission par l'API (premier arrivé gagne)."""
    s, m = call('POST', f'driver/me/missions/{ref}/accept', DRIVER_TOKEN)
    ok(s == 200, f'acceptation de la mission : {s} {m}')
    expected = 'AwaitingPayment' if momo else 'Preparing'
    ok(m['mission']['orderStatus'] == expected, f'après acceptation : {m["mission"]["orderStatus"]}')


def webhook(ref, status, amount, signature=None):
    body = json.dumps({'id': 'evt_' + uuid.uuid4().hex, 'type': f'payment.{status}',
                       'data': {'reference': ref, 'status': status, 'amount': amount}}).encode()
    sig = signature if signature is not None else hmac.new(HASH, body, hashlib.sha256).hexdigest()
    s, _ = call('POST', 'payments/webhooks/notchpay', raw=body, headers={'X-Notch-Signature': sig})
    return s


def operator_answers(payment_ref, order_ref, token, status, amount, expected_payment_status):
    """Résultat de l'opérateur : simulé (webhook signé) avec le faux Notch Pay ; avec le vrai bac à sable, on attend
    qu'il arrive (webhook via ngrok, ou vérification de l'API après 2 min)."""
    if not REAL:
        ok(webhook(payment_ref, status, amount) == 200, f'webhook {status} refusé')
        return
    deadline = time.time() + 240
    while time.time() < deadline:
        if get(token, order_ref)['paymentStatus'] == expected_payment_status:
            return
        time.sleep(5)
    raise AssertionError(f'pas de résultat « {expected_payment_status} » de Notch Pay en 4 min (webhook/ngrok ?)')


def on_the_way(product, method='CashOnDelivery'):
    """Commande acceptée par le magasin, mission acceptée puis récupérée par le livreur de test."""
    s, o = order(client_token, store_id, product, 1, method)
    ok(s == 201, f'commande : {s} {o}')
    ref = o['reference']
    ok(call('POST', f'store/orders/{ref}/accept', store_token)[0] == 204, 'acceptation magasin')
    driver_accepts(ref, driver_id, momo=False)
    o['estimate_before'] = estimate(ref)  # écran 11 : livreur trouvé (paiement à la livraison)
    s, m = call('POST', f'driver/me/missions/{ref}/pickup', DRIVER_TOKEN)
    ok(s == 200 and m['mission']['orderStatus'] == 'InDelivery', f'récupération : {s} {m}')
    o['estimate_after'] = estimate(ref)  # recalculée à « J'ai récupéré la commande »
    return o


def estimate(ref):
    """« Livraison estimée » du détail de commande : plage de 10 min (début, fin)."""
    o = get(client_token, ref)
    ok(o['estimatedDeliveryFrom'] and o['estimatedDeliveryTo'], f'pas de livraison estimée : {o["status"]}')
    start, end = (datetime.fromisoformat(o[k].replace('Z', '+00:00')) for k in ('estimatedDeliveryFrom', 'estimatedDeliveryTo'))
    ok((end - start).total_seconds() == 600 and start.minute % 10 == 0, f'plage : {start} – {end}')
    return start


def scenario(name):
    def wrap(fn):
        def run():
            try:
                detail = fn()
                results.append((name, 'OK', detail or ''))
            except Exception as e:
                results.append((name, 'KO', f'{type(e).__name__}: {e}'))
        return run
    return wrap


# ---------------- Préparation ----------------
store_token, _ = login('plateau@demo.boitexpress.cm')
client_token, client_id = login('client@demo.boitexpress.cm')
client2_token, _ = register('Client Deux')
driver_id, DRIVER_TOKEN = register_driver('Livreur Test')
s, me = call('GET', 'store/me', store_token)
store_id = me['id']
# Magasin ouvert à toute heure (jours : 0 = dimanche … 6 = samedi), sinon les scénarios dépendent de l'heure du lancement.
s, r = call('PUT', 'store/me/opening-hours', store_token,
            {'days': [{'dayOfWeek': d, 'opens': '00:00:00', 'closes': '23:59:00', 'isClosed': False} for d in range(7)]})
ok(s in (200, 204), f'horaires du magasin de démo : {s} {r}')
s, products = call('GET', 'store/me/products?pageSize=50', store_token)
items = products['items'] if isinstance(products, dict) and 'items' in products else products
pids = [p['id'] for p in items if p.get('stock', 0) >= 10 and p.get('isActive', True)]
ok(len(pids) >= 4, f'produits du magasin de démo : {len(pids)}')
P1, P2, P3, P4 = pids[:4]

# Expiration : commande lancée tout de suite (délai magasin réglé à 1 minute dans la base de test).
expiring_status, expiring = order(client_token, store_id, P4, 2, 'CashOnDelivery')
stock4_after_order = stock(P4)
started = time.time()


@scenario('1. Mobile Money nominal')
def s1():
    s, o = order(client_token, store_id, P1, 1, 'MtnMobileMoney')
    ok(s == 201, f'commande : {s} {o}')
    ref = o['reference']
    ok(not o['canPay'], 'Payer possible avant le magasin')
    ok(call('POST', f'store/orders/{ref}/accept', store_token)[0] == 204, 'acceptation magasin')
    ok(get(client_token, ref)['status'] == 'AcceptedByStore', 'pas en recherche de livreur')
    ok(not get(client_token, ref)['canPay'], 'Payer possible avant le livreur')
    driver_accepts(ref, driver_id, momo=True)
    o = get(client_token, ref)
    ok(o['status'] == 'AwaitingPayment' and o['canPay'], f'attente du paiement : {o["status"]}')
    s, p = call('POST', f'orders/{ref}/pay', client_token, {'phoneNumber': SUCCESS_PHONE})
    ok(s == 200 and p['status'] == 'AwaitingConfirmation', f'paiement lancé : {s} {p}')
    operator_answers(p['reference'], ref, client_token, 'complete', o['total'], 'Paid')
    o = get(client_token, ref)
    ok(o['status'] == 'Preparing' and o['paidAt'] and o['paymentStatus'] == 'Paid', f'après paiement : {o["status"]} {o["paymentStatus"]}')
    return f'{ref} : Placée → acceptée → livreur → payée → En préparation'


@scenario('2. Paiement à la livraison')
def s2():
    s, o = order(client_token, store_id, P2, 1, 'CashOnDelivery')
    ok(s == 201, f'commande : {s} {o}')
    ref = o['reference']
    ok(call('POST', f'store/orders/{ref}/accept', store_token)[0] == 204, 'acceptation magasin')
    driver_accepts(ref, driver_id, momo=False)
    o = get(client_token, ref)
    ok(o['status'] == 'Preparing' and not o['canPay'], f'statut : {o["status"]}')
    return f'{ref} : acceptée → livreur → En préparation, sans paiement'


@scenario('3. Refus du magasin (rupture)')
def s3():
    before = stock(P3)
    s, o = order(client_token, store_id, P3, 2, 'CashOnDelivery')
    ok(s == 201, f'commande : {s}')
    ref = o['reference']
    ok(stock(P3) == before - 2, 'stock non réservé')
    s, r = call('POST', f'store/orders/{ref}/reject', store_token, {'reason': 'OutOfStock', 'details': None})
    ok(s == 204, f'refus : {s} {r}')
    o = get(client_token, ref)
    ok(o['status'] == 'RejectedByStore', f'statut : {o["status"]}')
    ok(o['rejectionReason'] and 'rupture' in o['rejectionReason'], f'motif : {o["rejectionReason"]}')
    ok(o['suggestOrderElsewhere'], '« Commander ailleurs » non proposé')
    ok(stock(P3) == before, f'stock non rendu : {stock(P3)} au lieu de {before}')
    s, mine = call('GET', 'orders/mine', client_token)
    ok(any(i['reference'] == ref and i['rejectionReason'] for i in mine['items']), 'motif absent de « Mes commandes »')
    return f'{ref} : refusée, motif « {o["rejectionReason"]} », stock rendu ({before})'


@scenario('5. Paiement refusé → réessai → paiement à la livraison')
def s5():
    s, o = order(client_token, store_id, P1, 1, 'MtnMobileMoney')
    ok(s == 201, f'commande : {s}')
    ref = o['reference']
    call('POST', f'store/orders/{ref}/accept', store_token)
    driver_accepts(ref, driver_id, momo=True)
    s, p1 = call('POST', f'orders/{ref}/pay', client_token, {'phoneNumber': REFUSED_PHONE})
    ok(s == 200, f'1er paiement : {s} {p1}')
    operator_answers(p1['reference'], ref, client_token, 'failed', o['total'], 'Failed')
    o = get(client_token, ref)
    ok(o['status'] == 'AwaitingPayment' and o['paymentStatus'] == 'Failed' and o['canPay'], f'après refus : {o["status"]} {o["paymentStatus"]}')
    s, p2 = call('POST', f'orders/{ref}/pay', client_token, {'phoneNumber': REFUSED_PHONE})
    ok(s == 200 and p2['reference'] != p1['reference'], f'réessai : {s} {p2}')
    operator_answers(p2['reference'], ref, client_token, 'failed', o['total'], 'Failed')
    s, o = call('POST', f'orders/{ref}/payment-method', client_token, {'paymentMethod': 'CashOnDelivery'})
    ok(s == 200 and o['status'] == 'Preparing' and o['paymentMethod'] == 'CashOnDelivery', f'passage à la livraison : {s} {o}')
    return f'{ref} : refusé, réessai refusé, passage au paiement à la livraison → En préparation'


@scenario('6. Webhook rejoué deux fois')
def s6():
    s, o = order(client_token, store_id, P2, 1, 'MtnMobileMoney')
    ref = o['reference']
    call('POST', f'store/orders/{ref}/accept', store_token)
    driver_accepts(ref, driver_id, momo=True)
    s, p = call('POST', f'orders/{ref}/pay', client_token, {'phoneNumber': SUCCESS_PHONE})
    ok(webhook(p['reference'], 'complete', o['total'], signature='00' * 32) == 401, 'mauvaise signature acceptée')
    ok(get(client_token, ref)['status'] == 'AwaitingPayment', 'mauvaise signature a eu un effet')
    operator_answers(p['reference'], ref, client_token, 'complete', o['total'], 'Paid')  # 1er webhook
    paid_at = get(client_token, ref)['paidAt']
    ok(webhook(p['reference'], 'complete', o['total']) == 200, 'webhook rejoué')  # même transaction, signée
    o = get(client_token, ref)
    with db() as c:
        rows = c.execute('select p.status from payments p join orders o on o.id=p.order_id where o.reference=?', (ref,)).fetchall()
    ok(len(rows) == 1, f'{len(rows)} paiements en base')
    ok(o['paidAt'] == paid_at and o['status'] == 'Preparing', 'second webhook a modifié la commande')
    return f'{ref} : signature fausse → 401 sans effet ; 2 webhooks → 1 seul paiement, payée une fois'


@scenario('7. Dernière bouteille, deux clients en même temps')
def s7():
    current = stock(P3)
    s, r = call('PATCH', f'store/me/products/{P3}/stock', store_token, {'delta': 1 - current})
    ok(s == 200, f'stock à 1 : {s} {r}')
    ok(stock(P3) == 1, 'stock pas à 1')
    out = {}
    barrier = threading.Barrier(2)

    def buy(name, token):
        barrier.wait()
        out[name] = order(token, store_id, P3, 1, 'CashOnDelivery')

    threads = [threading.Thread(target=buy, args=(n, t)) for n, t in (('client 1', client_token), ('client 2', client2_token))]
    [t.start() for t in threads]
    [t.join() for t in threads]
    codes = sorted(v[0] for v in out.values())
    ok(codes == [201, 409], f'réponses : {codes} {out}')
    refused = next(v[1] for v in out.values() if v[0] == 409)
    ok(refused.get('code') == 'out_of_stock', f'code : {refused}')
    ok(stock(P3) == 0, f'stock final : {stock(P3)}')
    return 'une commande créée (201), l\'autre refusée (409 out_of_stock), stock 0'


@scenario('4. Expiration (magasin sans réponse)')
def s4():
    ok(expiring_status == 201, f'commande : {expiring_status} {expiring}')
    ref = expiring['reference']
    deadline = started + 200
    status = None
    while time.time() < deadline:
        status = get(client_token, ref)['status']
        if status == 'Expired':
            break
        time.sleep(5)
    ok(status == 'Expired', f'statut après {int(time.time() - started)} s : {status}')
    ok(stock(P4) == stock4_after_order + 2, 'stock non rendu')
    return f'{ref} : Expirée après {int(time.time() - started)} s (délai réglé à 1 min), stock rendu'


@scenario('8. Remise : contrôle d\'âge obligatoire')
def s8():
    o = on_the_way(P2)
    ref, total = o['reference'], o['total']
    ok(o['estimate_after'] < o['estimate_before'], f'estimation non recalculée : {o["estimate_before"]} puis {o["estimate_after"]}')
    s, r = call('POST', f'driver/me/missions/{ref}/deliver', DRIVER_TOKEN,
                {'idVerified': False, 'idDocument': 'NationalIdCard', 'cashCollected': True, 'amountReceived': total})
    ok(s == 400, f'remise sans pièce vérifiée : {s} {r}')
    s, r = call('POST', f'driver/me/missions/{ref}/deliver', DRIVER_TOKEN,
                {'idVerified': True, 'idDocument': 'Passport', 'cashCollected': True, 'amountReceived': total - 500})
    ok(s == 400 and r.get('code') == 'cash_amount_mismatch', f'montant faux : {s} {r}')
    ok(get(client_token, ref)['status'] == 'InDelivery', 'commande remise malgré le refus')
    s, m = call('POST', f'driver/me/missions/{ref}/deliver', DRIVER_TOKEN,
                {'idVerified': True, 'idDocument': 'Passport', 'cashCollected': True, 'amountReceived': total})
    ok(s == 200 and m['mission']['orderStatus'] == 'Delivered', f'remise : {s} {m}')
    s, sm = call('GET', 'driver/me/summary', DRIVER_TOKEN)
    ok(s == 200 and sm['deliveredToday'] >= 1 and sm['cashToRemit'] >= total, f'tuiles livreur : {sm}')
    ok(not get(client_token, ref)['estimatedDeliveryFrom'], 'estimation encore affichée après la livraison')
    return (f'{ref} : estimée {o["estimate_before"]:%H:%M} puis {o["estimate_after"]:%H:%M} (UTC) à la récupération ; '
            f'400 sans pièce, 400 montant faux, puis Livrée ; {int(total)} F à reverser')


@scenario('9. Échec pour âge : signalement en A5')
def s9():
    before = stock(P1)  # P3 est épuisé par le scénario 7
    o = on_the_way(P1)
    ref = o['reference']
    s, m = call('POST', f'driver/me/missions/{ref}/fail', DRIVER_TOKEN, {'reason': 'AgeNotProven'})
    ok(s == 200 and m['mission']['orderStatus'] == 'DeliveryFailed', f'échec : {s} {m}')
    ok(stock(P1) == before, f'stock non rendu : {stock(P1)} au lieu de {before}')
    admin_token, _ = login('admin@e2e.local')
    s, page = call('GET', 'admin/customers/reports', admin_token)
    ok(s == 200, f'A5 : {s} {page}')
    line = next((i for i in page['items'] if i['orderReference'] == ref), None)
    ok(line and line['type'] == 'AgeRefusedAtDelivery', f'signalement absent de A5 : {page}')
    return f'{ref} : Échouée, stock rendu, signalement « {line["comment"]} » visible en A5'


for run in (s1, s2, s3, s5, s6, s7, s8, s9, s4):
    run()

for name, state, detail in sorted(results):
    print(f'{state} | {name} | {detail}')

sys.exit(0 if all(state == 'OK' for _, state, _ in results) else 1)
