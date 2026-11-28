# Direct Co-op

## Русский

Бывало, что хост уже загрузился в мир, а вы всё ещё смотрите на экран загрузки? Монстры тем временем успевают напасть, и, когда вы наконец получаете управление, ваш персонаж уже потерял большую часть здоровья.

Direct Co-op подключает игроков напрямую к IP-адресу хоста. Если задержка при входе связана с сетевым маршрутом, прямое подключение может её сократить.

Кнопка **Создать P2P лобби** в меню **Отправиться вместе** открывает приватное лобби до четырёх игроков.

1. Установите и включите одинаковую версию мода у всех игроков. [Сборка и установка](../build.md#direct-co-op)
2. Подключите все ПК к общей приватной сети. Мод находит IPv4 хоста на интерфейсе Tailscale автоматически. Для другой сети откройте настройки мода на ПК хоста и укажите локальный адрес в поле **IPv4 хоста**. Хост принимает игровой трафик на TCP-порту `47770`.
3. Хост нажимает **Создать P2P лобби**, а затем штатную кнопку **Пригласить** в лобби. Гости принимают приглашение в Steam.

В Tailscale команда `tailscale status` показывает маршрут до второго ПК. При `direct` игровые пакеты идут напрямую, при `relay` они проходят через ретранслятор Tailscale.

## English

Ever had the host load into the world while you were still stuck on the loading screen? Monsters can start attacking before you can move, leaving your character with most of their health gone by the time you take control.

Direct Co-op connects players directly to the host’s IP address. If the network route is slowing you down, a direct connection can help you get into the game sooner.

**Create P2P Lobby** in the co-op menu opens a private lobby for up to four players.

1. Install and enable the same version of the mod for every player. [Build and install](../build.md#direct-co-op)
2. Connect all PCs to the same private network. The mod detects the host's Tailscale IPv4 automatically. For another network, open the mod settings on the host and enter the local address in **Host IPv4**. The game listens on TCP port `47770`.
3. The host clicks **Create P2P Lobby**, then uses the usual **Invite** button in the lobby. Guests accept the invite in Steam.

In Tailscale, run `tailscale status` to check the route. A `direct` connection sends packets peer to peer. A `relay` connection uses a Tailscale relay.

## Deutsch

Ist der Host schon in der Spielwelt, während du noch den Ladebildschirm siehst? Die Monster greifen bereits an, und sobald du deine Figur steuern kannst, hat sie schon einen Großteil ihrer Lebenspunkte verloren.

Direct Co-op verbindet alle Spieler direkt mit der IP-Adresse des Hosts. Wenn der Netzwerkweg für die Verzögerung verantwortlich ist, kann eine direkte Verbindung den Einstieg ins Spiel beschleunigen.

Erstelle im Koop-Menü über **Create P2P Lobby** eine private Lobby für bis zu vier Spieler und lade deine Freunde über Steam ein. Alle brauchen dieselbe Mod-Version und Zugang zum selben privaten Netzwerk.

## Español (Latinoamérica)

¿Te ha pasado que el anfitrión ya está en el mundo mientras tú sigues en la pantalla de carga? Los monstruos empiezan a atacar y, cuando por fin puedes controlar a tu personaje, ya perdió gran parte de su salud.

Direct Co-op conecta a los jugadores directamente a la dirección IP del anfitrión. Si la demora se debe a la ruta de red, una conexión directa puede ayudarte a entrar antes a la partida.

Crea una sala privada para hasta cuatro jugadores con **Create P2P Lobby** en el menú cooperativo e invita a tus amigos por Steam. Todos necesitan la misma versión del mod y acceso a la misma red privada.

## Français

L’hôte est déjà dans le monde alors que vous êtes encore sur l’écran de chargement. Ça vous est déjà arrivé ? Les monstres peuvent attaquer entre-temps et, quand vous prenez enfin les commandes, votre personnage a déjà perdu une bonne partie de ses points de vie.

Direct Co-op relie les joueurs directement à l’adresse IP de l’hôte. Si le trajet des données sur le réseau est en cause, cette connexion directe peut vous faire entrer plus vite dans la partie.

Créez un salon privé pour quatre joueurs maximum avec **Create P2P Lobby** dans le menu coopératif, puis invitez vos amis via Steam. Tout le monde doit utiliser la même version du mod et avoir accès au même réseau privé.

## Italiano

Ti è mai capitato che l’host fosse già nel mondo di gioco mentre tu eri ancora alla schermata di caricamento? Nel frattempo i mostri iniziano ad attaccare e, quando finalmente puoi muoverti, il tuo personaggio ha già perso gran parte della salute.

Direct Co-op collega i giocatori direttamente all’indirizzo IP dell’host. Se il ritardo dipende dal percorso di rete, una connessione diretta può aiutarti a entrare prima in partita.

Crea una lobby privata per un massimo di quattro giocatori con **Create P2P Lobby** nel menu cooperativo e invita gli amici tramite Steam. Tutti devono avere la stessa versione della mod e accedere alla stessa rete privata.

## 日本語

ホストはもうゲームの世界に入っているのに、自分はまだロード画面のまま、ということはありませんか？ その間にモンスターが襲ってきて、ようやく操作できるようになった頃には、キャラクターの体力が大きく削られていることもあります。

Direct Co-opでは、各プレイヤーがホストのIPアドレスに直接接続します。通信経路が遅延の原因なら、直接接続することで早くゲームに入れる場合があります。

協力プレイメニューの「Create P2P Lobby」で最大4人の非公開ロビーを作り、Steamからフレンドを招待できます。全員が同じバージョンのMODを使い、同じプライベートネットワークに接続してください。

## 한국어

호스트는 이미 게임에 들어갔는데, 나는 아직 로딩 화면에 머물러 있던 적 있나요? 그사이에 몬스터가 공격을 시작해서, 겨우 캐릭터를 조작할 수 있게 됐을 때는 이미 체력이 크게 깎여 있기도 합니다.

Direct Co-op은 플레이어를 호스트의 IP 주소에 직접 연결합니다. 네트워크 경로가 지연의 원인이라면 직접 연결로 게임에 더 빨리 들어갈 수 있습니다.

협동 플레이 메뉴의 ‘Create P2P Lobby’에서 최대 4명이 함께할 수 있는 비공개 로비를 만들고 Steam으로 친구를 초대하세요. 모두 같은 버전의 모드를 사용하고 같은 사설 네트워크에 연결해야 합니다.

## Polski

Zdarzyło ci się, że host był już w świecie gry, a ty wciąż widziałeś ekran ładowania? Potwory w tym czasie zaczynają atakować, a gdy wreszcie przejmujesz kontrolę, twoja postać straciła już sporą część zdrowia.

Direct Co-op łączy graczy bezpośrednio z adresem IP hosta. Jeśli opóźnienie wynika z trasy sieciowej, bezpośrednie połączenie może pomóc ci szybciej wejść do gry.

W menu trybu współpracy wybierz **Create P2P Lobby**, aby utworzyć prywatne lobby dla maksymalnie czterech graczy, a następnie zaproś znajomych przez Steam. Wszyscy muszą używać tej samej wersji moda i mieć dostęp do tej samej sieci prywatnej.

## Português (Brasil)

Já aconteceu de o anfitrião entrar no mundo enquanto você ainda estava na tela de carregamento? Os monstros podem começar a atacar nesse intervalo e, quando você finalmente consegue controlar seu personagem, ele já perdeu boa parte da vida.

O Direct Co-op conecta os jogadores diretamente ao endereço IP do anfitrião. Se o atraso for causado pela rota de rede, uma conexão direta pode ajudar você a entrar mais rápido na partida.

Use **Create P2P Lobby** no menu cooperativo para criar uma sala privada para até quatro jogadores e convide seus amigos pelo Steam. Todos precisam da mesma versão do mod e de acesso à mesma rede privada.

## Türkçe

Oturumu kuran oyuncu çoktan oyun dünyasına girmişken sen hâlâ yükleme ekranında kaldın mı? Bu sırada canavarlar saldırmaya başlıyor. Sonunda karakterini kontrol edebildiğinde canının büyük bir kısmı çoktan gitmiş olabiliyor.

Direct Co-op, oyuncuları oturumu kuran kişinin IP adresine doğrudan bağlar. Gecikmenin kaynağı ağ rotasıysa doğrudan bağlantı oyuna daha çabuk girmeni sağlayabilir.

Eşli oyun menüsünde **Create P2P Lobby** ile dört kişiye kadar özel bir lobi kur ve arkadaşlarını Steam üzerinden davet et. Herkes aynı mod sürümünü kullanmalı ve aynı özel ağa erişebilmelidir.

## 简体中文

你遇到过这种情况吗？房主已经进入游戏，你却还卡在加载界面。怪物趁这段时间发起攻击，等你终于能操控角色时，生命值已经掉了一大截。

Direct Co-op 让玩家通过 IP 地址直接连接到房主。如果延迟出在网络路由上，直连有助于更快进入游戏。

在联机菜单里选择「Create P2P Lobby」，创建最多容纳 4 人的私人大厅，再通过 Steam 邀请好友。所有玩家都需要安装相同版本的模组，并接入同一个专用网络。

## 繁體中文

你有沒有遇過房主早已進入遊戲，你卻還停在載入畫面的情況？怪物這時就開始攻擊，等你終於能操控角色時，生命值已經掉了一大截。

Direct Co-op 讓玩家透過 IP 位址直接連線到房主。如果延遲來自網路路由，直連有助於更快進入遊戲。

在合作選單中選擇「Create P2P Lobby」，建立最多可容納 4 人的私人房間，再透過 Steam 邀請好友。所有玩家都需要安裝相同版本的模組，並連上同一個私人網路。

## Демонстрация / Gameplay

![Кнопка «Создать P2P лобби» в меню кооператива / Create P2P Lobby button in the co-op menu](images/coop-menu.png)
