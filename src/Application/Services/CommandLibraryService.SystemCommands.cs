using NexusTerm.Application.Interfaces;
using NexusTerm.Domain.Models;

namespace NexusTerm.Application.Services;

public partial class CommandLibraryService
{
    private static List<CommandSnippet> InitializeSystemCommands()
    {
        return new List<CommandSnippet>
        {
            // ─── 1. Système & Monitoring ───
            new() {
                Id = "sys_htop",
                Title = "Ressources système (htop / top)",
                CommandText = "htop || top",
                Category = "Système & Monitoring",
                Description = "Affiche l'utilisation CPU et Mémoire en direct",
                IsSystem = true
            },
            new() {
                Id = "sys_df",
                Title = "Espace disque détaillé",
                CommandText = "df -hT",
                Category = "Système & Monitoring",
                Description = "Affiche l'espace disque et type de filesystem",
                IsSystem = true
            },
            new() {
                Id = "sys_free",
                Title = "Mémoire RAM & Swap",
                CommandText = "free -h",
                Category = "Système & Monitoring",
                Description = "Affiche la mémoire disponible et le swap",
                IsSystem = true
            },
            new() {
                Id = "sys_uptime",
                Title = "Uptime & Charge moyenne",
                CommandText = "uptime",
                Category = "Système & Monitoring",
                Description = "Affiche le temps de fonctionnement et le load average",
                IsSystem = true
            },
            new() {
                Id = "sys_top_mem",
                Title = "Top 10 processus par mémoire",
                CommandText = "ps aux --sort=-%mem | head -n 11",
                Category = "Système & Monitoring",
                Description = "Liste les 10 processus les plus consommateurs en RAM",
                IsSystem = true
            },
            new() {
                Id = "sys_top_cpu",
                Title = "Top 10 processus par CPU",
                CommandText = "ps aux --sort=-%cpu | head -n 11",
                Category = "Système & Monitoring",
                Description = "Liste les 10 processus les plus consommateurs en CPU",
                IsSystem = true
            },
            new() {
                Id = "sys_du",
                Title = "Taille d'un dossier",
                CommandText = "du -sh {{Dossier:/var/log}}",
                Category = "Système & Monitoring",
                Description = "Calcule et résume l'espace disque occupé par un dossier",
                IsSystem = true
            },

            // ─── 2. Paquets & Mises à jour ───
            // ─── A. Debian / Ubuntu (APT) ───
            new() {
                Id = "apt_update_upgrade",
                Title = "Mise à jour complète (update + upgrade -y)",
                CommandText = "sudo apt update && sudo apt upgrade -y",
                Category = "Paquets (Debian / Ubuntu - APT)",
                Description = "Actualise les dépôts puis met à jour tous les paquets installés",
                IsSystem = true
            },
            new() {
                Id = "apt_update",
                Title = "Actualiser les dépôts (apt update)",
                CommandText = "sudo apt update",
                Category = "Paquets (Debian / Ubuntu - APT)",
                Description = "Met à jour la liste des paquets disponibles",
                IsSystem = true
            },
            new() {
                Id = "apt_list_upgradable",
                Title = "Lister les paquets pouvant être mis à jour (apt list --upgradable)",
                CommandText = "apt list --upgradable",
                Category = "Paquets (Debian / Ubuntu - APT)",
                Description = "Affiche la liste des paquets installés ayant une nouvelle version disponible dans les dépôts",
                IsSystem = true
            },
            new() {
                Id = "apt_list_installed",
                Title = "Lister tous les paquets installés (apt list --installed)",
                CommandText = "apt list --installed",
                Category = "Paquets (Debian / Ubuntu - APT)",
                Description = "Affiche tous les paquets actuellement installés sur le système",
                IsSystem = true
            },
            new() {
                Id = "apt_upgrade",
                Title = "Mettre à jour les paquets (apt upgrade)",
                CommandText = "sudo apt upgrade -y",
                Category = "Paquets (Debian / Ubuntu - APT)",
                Description = "Télécharge et installe les versions les plus récentes des paquets",
                IsSystem = true
            },
            new() {
                Id = "apt_upgrade_dry_run",
                Title = "Simuler la mise à jour sans l'appliquer (dry-run)",
                CommandText = "sudo apt upgrade --dry-run",
                Category = "Paquets (Debian / Ubuntu - APT)",
                Description = "Simule l'exécution de la mise à jour pour voir les changements sans rien modifier",
                IsSystem = true
            },
            new() {
                Id = "apt_dist_upgrade",
                Title = "Mise à niveau avancée (dist-upgrade)",
                CommandText = "sudo apt dist-upgrade -y",
                Category = "Paquets (Debian / Ubuntu - APT)",
                Description = "Met à niveau les paquets avec résolution intelligente des dépendances",
                IsSystem = true
            },
            new() {
                Id = "apt_show",
                Title = "Afficher les détails d'un paquet (apt show)",
                CommandText = "apt show {{Paquet:curl}}",
                Category = "Paquets (Debian / Ubuntu - APT)",
                Description = "Affiche les métadonnées détaillées (version, dépendances, taille, mainteneur) d'un paquet",
                IsSystem = true
            },
            new() {
                Id = "apt_policy",
                Title = "Vérifier la politique et versions disponibles (apt-cache policy)",
                CommandText = "apt-cache policy {{Paquet:curl}}",
                Category = "Paquets (Debian / Ubuntu - APT)",
                Description = "Affiche la version installée, la version candidate et les priorités de dépôts",
                IsSystem = true
            },
            new() {
                Id = "apt_showhold",
                Title = "Lister les paquets bloqués/verrouillés (apt-mark showhold)",
                CommandText = "apt-mark showhold",
                Category = "Paquets (Debian / Ubuntu - APT)",
                Description = "Affiche la liste des paquets configurés pour ne pas être mis à jour automatiquement",
                IsSystem = true
            },
            new() {
                Id = "apt_autoremove",
                Title = "Nettoyer les dépendances orphelines (autoremove)",
                CommandText = "sudo apt autoremove -y",
                Category = "Paquets (Debian / Ubuntu - APT)",
                Description = "Supprime les paquets installés comme dépendances qui ne sont plus nécessaires",
                IsSystem = true
            },
            new() {
                Id = "apt_clean",
                Title = "Vider le cache des paquets (clean & autoclean)",
                CommandText = "sudo apt clean && sudo apt autoclean",
                Category = "Paquets (Debian / Ubuntu - APT)",
                Description = "Libère de l'espace disque en supprimant les fichiers .deb téléchargés",
                IsSystem = true
            },
            new() {
                Id = "apt_install",
                Title = "Installer un paquet",
                CommandText = "sudo apt install -y {{Paquet:curl}}",
                Category = "Paquets (Debian / Ubuntu - APT)",
                Description = "Télécharge et installe le paquet spécifié",
                IsSystem = true
            },
            new() {
                Id = "apt_search",
                Title = "Rechercher un paquet",
                CommandText = "apt search {{Mot_Cle}}",
                Category = "Paquets (Debian / Ubuntu - APT)",
                Description = "Recherche un paquet dans les dépôts par mot-clé",
                IsSystem = true
            },

            // ─── B. RHEL / Rocky / Alma / Fedora / CentOS (DNF / YUM) ───
            new() {
                Id = "dnf_upgrade",
                Title = "Mise à jour complète (dnf upgrade -y)",
                CommandText = "sudo dnf upgrade -y || sudo yum update -y",
                Category = "Paquets (RHEL / Fedora - DNF)",
                Description = "Actualise et met à niveau tous les paquets RPM",
                IsSystem = true
            },
            new() {
                Id = "dnf_check_update",
                Title = "Vérifier les mises à jour disponibles (dnf check-update)",
                CommandText = "sudo dnf check-update || sudo yum check-update",
                Category = "Paquets (RHEL / Fedora - DNF)",
                Description = "Liste les paquets RPM ayant une mise à jour disponible",
                IsSystem = true
            },
            new() {
                Id = "dnf_list_installed",
                Title = "Lister les paquets installés (dnf list --installed)",
                CommandText = "dnf list --installed || yum list installed",
                Category = "Paquets (RHEL / Fedora - DNF)",
                Description = "Affiche la totalité des paquets RPM installés sur le système",
                IsSystem = true
            },
            new() {
                Id = "dnf_install",
                Title = "Installer un paquet",
                CommandText = "sudo dnf install -y {{Paquet:curl}} || sudo yum install -y {{Paquet:curl}}",
                Category = "Paquets (RHEL / Fedora - DNF)",
                Description = "Télécharge et installe un paquet RPM",
                IsSystem = true
            },
            new() {
                Id = "dnf_autoremove",
                Title = "Nettoyer les dépendances orphelines (autoremove)",
                CommandText = "sudo dnf autoremove -y || sudo yum autoremove -y",
                Category = "Paquets (RHEL / Fedora - DNF)",
                Description = "Supprime les dépendances inutilisées",
                IsSystem = true
            },
            new() {
                Id = "dnf_clean",
                Title = "Nettoyer le cache des paquets (clean all)",
                CommandText = "sudo dnf clean all || sudo yum clean all",
                Category = "Paquets (RHEL / Fedora - DNF)",
                Description = "Vide les métadonnées et paquets en cache",
                IsSystem = true
            },
            new() {
                Id = "dnf_search",
                Title = "Rechercher un paquet",
                CommandText = "dnf search {{Mot_Cle}} || yum search {{Mot_Cle}}",
                Category = "Paquets (RHEL / Fedora - DNF)",
                Description = "Recherche un paquet dans les dépôts DNF/YUM",
                IsSystem = true
            },

            // ─── C. Arch Linux / Manjaro (Pacman) ───
            new() {
                Id = "pacman_update_upgrade",
                Title = "Mise à jour complète (pacman -Syu)",
                CommandText = "sudo pacman -Syu --noconfirm",
                Category = "Paquets (Arch / Manjaro - Pacman)",
                Description = "Synchronise les dépôts et met à jour tous les paquets du système",
                IsSystem = true
            },
            new() {
                Id = "pacman_sync",
                Title = "Actualiser les dépôts (pacman -Sy)",
                CommandText = "sudo pacman -Sy",
                Category = "Paquets (Arch / Manjaro - Pacman)",
                Description = "Télécharge la liste des dernières versions disponibles",
                IsSystem = true
            },
            new() {
                Id = "pacman_check_updates",
                Title = "Vérifier les paquets à mettre à jour (pacman -Qu)",
                CommandText = "pacman -Qu",
                Category = "Paquets (Arch / Manjaro - Pacman)",
                Description = "Liste les paquets installés pour lesquels une mise à jour est disponible",
                IsSystem = true
            },
            new() {
                Id = "pacman_list_installed",
                Title = "Lister les paquets installés explicitement (pacman -Qe)",
                CommandText = "pacman -Qe",
                Category = "Paquets (Arch / Manjaro - Pacman)",
                Description = "Liste les paquets installés manuellement (hors dépendances automatiques)",
                IsSystem = true
            },
            new() {
                Id = "pacman_install",
                Title = "Installer un paquet (pacman -S)",
                CommandText = "sudo pacman -S --noconfirm {{Paquet:curl}}",
                Category = "Paquets (Arch / Manjaro - Pacman)",
                Description = "Installe un ou plusieurs paquets depuis les dépôts Arch",
                IsSystem = true
            },
            new() {
                Id = "pacman_remove_orphans",
                Title = "Supprimer les paquets orphelins (pacman -Qtdq)",
                CommandText = "sudo pacman -Rns $(pacman -Qtdq)",
                Category = "Paquets (Arch / Manjaro - Pacman)",
                Description = "Nettoie toutes les dépendances orphelines inutilisées",
                IsSystem = true
            },
            new() {
                Id = "pacman_clean",
                Title = "Nettoyer le cache pacman (paccache / -Sc)",
                CommandText = "sudo pacman -Sc --noconfirm",
                Category = "Paquets (Arch / Manjaro - Pacman)",
                Description = "Supprime les anciens paquets téléchargés du cache",
                IsSystem = true
            },
            new() {
                Id = "pacman_search",
                Title = "Rechercher un paquet (pacman -Ss)",
                CommandText = "pacman -Ss {{Mot_Cle}}",
                Category = "Paquets (Arch / Manjaro - Pacman)",
                Description = "Recherche un paquet dans la base de données Pacman",
                IsSystem = true
            },

            // ─── D. openSUSE / SLES (Zypper) ───
            new() {
                Id = "zypper_refresh_update",
                Title = "Mise à jour complète (zypper ref && dup/up)",
                CommandText = "sudo zypper refresh && sudo zypper update -y",
                Category = "Paquets (openSUSE - Zypper)",
                Description = "Actualise les dépôts et applique les mises à jour",
                IsSystem = true
            },
            new() {
                Id = "zypper_install",
                Title = "Installer un paquet (zypper in)",
                CommandText = "sudo zypper install -y {{Paquet:curl}}",
                Category = "Paquets (openSUSE - Zypper)",
                Description = "Télécharge et installe un paquet RPM avec Zypper",
                IsSystem = true
            },
            new() {
                Id = "zypper_clean",
                Title = "Nettoyer le cache (zypper clean)",
                CommandText = "sudo zypper clean --all",
                Category = "Paquets (openSUSE - Zypper)",
                Description = "Vide les caches de paquets locaux",
                IsSystem = true
            },
            new() {
                Id = "zypper_search",
                Title = "Rechercher un paquet (zypper se)",
                CommandText = "zypper search {{Mot_Cle}}",
                Category = "Paquets (openSUSE - Zypper)",
                Description = "Cherche un paquet dans les dépôts Zypper",
                IsSystem = true
            },

            // ─── E. Alpine Linux (APK) ───
            new() {
                Id = "apk_update_upgrade",
                Title = "Mise à jour complète (apk update && upgrade)",
                CommandText = "sudo apk update && sudo apk upgrade",
                Category = "Paquets (Alpine - APK)",
                Description = "Actualise l'index et met à jour les paquets installés",
                IsSystem = true
            },
            new() {
                Id = "apk_add",
                Title = "Installer un paquet (apk add)",
                CommandText = "sudo apk add {{Paquet:curl}}",
                Category = "Paquets (Alpine - APK)",
                Description = "Ajoute et installe un paquet Alpine",
                IsSystem = true
            },
            new() {
                Id = "apk_cache_clean",
                Title = "Nettoyer le cache APK",
                CommandText = "sudo apk cache clean || rm -rf /var/cache/apk/*",
                Category = "Paquets (Alpine - APK)",
                Description = "Vide les caches des paquets APK pour minimiser l'espace disque",
                IsSystem = true
            },
            new() {
                Id = "apk_search",
                Title = "Rechercher un paquet (apk search)",
                CommandText = "apk search -v {{Mot_Cle}}",
                Category = "Paquets (Alpine - APK)",
                Description = "Recherche un paquet dans les dépôts Alpine",
                IsSystem = true
            },

            // ─── 2. Réseau & Connectivité ───
            new() {
                Id = "net_ss",
                Title = "Ports en écoute",
                CommandText = "ss -tulpn",
                Category = "Réseau & Connectivité",
                Description = "Liste les ports TCP/UDP ouverts avec les processus associés",
                IsSystem = true
            },
            new() {
                Id = "net_ip_addr",
                Title = "Adresses IP & Interfaces (format condensé)",
                CommandText = "ip -c -br a",
                Category = "Réseau & Connectivité",
                Description = "Affiche l'état UP/DOWN et les adresses IP IPv4/IPv6 de chaque interface",
                IsSystem = true
            },
            new() {
                Id = "net_ip_route",
                Title = "Table de routage IP (ip route)",
                CommandText = "ip -c r",
                Category = "Réseau & Connectivité",
                Description = "Affiche les routes IPv4 et la passerelle par défaut (default gateway)",
                IsSystem = true
            },
            new() {
                Id = "net_established",
                Title = "Connexions actives établies",
                CommandText = "ss -tan state established || netstat -ant | grep ESTABLISHED",
                Category = "Réseau & Connectivité",
                Description = "Affiche les sessions réseau actuellement connectées",
                IsSystem = true
            },
            new() {
                Id = "net_tcpdump",
                Title = "Capture de paquets rapide (tcpdump)",
                CommandText = "sudo tcpdump -nn -i {{Interface:any}} port {{Port:80}} -c {{Nombre:50}}",
                Category = "Réseau & Connectivité",
                Description = "Capture les 50 premiers paquets sur un port sans résolution DNS",
                IsSystem = true
            },
            new() {
                Id = "net_traceroute",
                Title = "Tracé de route (mtr / traceroute)",
                CommandText = "mtr -rw -c 10 {{Cible:8.8.8.8}} || traceroute {{Cible:8.8.8.8}}",
                Category = "Réseau & Connectivité",
                Description = "Analyse les sauts et la perte de paquets vers un hôte distant",
                IsSystem = true
            },
            new() {
                Id = "net_test_port",
                Title = "Tester un port distant (nc)",
                CommandText = "nc -zv -w3 {{Hôte_ou_IP}} {{Port:80}}",
                Category = "Réseau & Connectivité",
                Description = "Teste la connectivité vers un port distant",
                IsSystem = true
            },
            new() {
                Id = "net_ping",
                Title = "Ping rapide (4 paquets)",
                CommandText = "ping -c 4 {{Cible:8.8.8.8}}",
                Category = "Réseau & Connectivité",
                Description = "Vérifie la latence vers une IP ou un domaine",
                IsSystem = true
            },
            new() {
                Id = "net_public_ip",
                Title = "Afficher l'IP publique",
                CommandText = "curl -s https://ifconfig.me",
                Category = "Réseau & Connectivité",
                Description = "Récupère l'adresse IP publique de la machine distante",
                IsSystem = true
            },

            // ─── 3. Services & Journaux (Systemd) ───
            new() {
                Id = "srv_list_running",
                Title = "Lister les services actifs (Running)",
                CommandText = "systemctl list-units --type=service --state=running",
                Category = "Services & Logs",
                Description = "Affiche tous les services systemd en cours d'exécution",
                IsSystem = true
            },
            new() {
                Id = "srv_list_all",
                Title = "Lister tous les services (Actifs & Inactifs)",
                CommandText = "systemctl list-units --type=service --all",
                Category = "Services & Logs",
                Description = "Liste l'ensemble des services avec leur statut actuel",
                IsSystem = true
            },
            new() {
                Id = "srv_list_failed",
                Title = "Lister les services en échec (Failed)",
                CommandText = "systemctl --failed --type=service",
                Category = "Services & Logs",
                Description = "Affiche les services ayant rencontré une erreur",
                IsSystem = true
            },
            new() {
                Id = "srv_list_unit_files",
                Title = "Lister les services au démarrage (Enabled/Disabled)",
                CommandText = "systemctl list-unit-files --type=service",
                Category = "Services & Logs",
                Description = "Liste les services activés ou désactivés pour le démarrage automatique",
                IsSystem = true
            },
            new() {
                Id = "srv_status",
                Title = "Statut d'un service",
                CommandText = "systemctl status {{Service:nginx}}",
                Category = "Services & Logs",
                Description = "Affiche le statut détaillé d'un service systemd",
                IsSystem = true
            },
            new() {
                Id = "srv_restart",
                Title = "Redémarrer un service",
                CommandText = "sudo systemctl restart {{Service:nginx}}",
                Category = "Services & Logs",
                Description = "Relance un service système avec sudo",
                IsSystem = true
            },
            new() {
                Id = "srv_logs_follow",
                Title = "Suivre les logs d'un service (Follow)",
                CommandText = "journalctl -u {{Service:nginx}} -f -n {{Lignes:100}}",
                Category = "Services & Logs",
                Description = "Suit les messages d'un service en temps réel",
                IsSystem = true
            },
            new() {
                Id = "srv_logs_boot_errors",
                Title = "Erreurs système du boot",
                CommandText = "journalctl -p 3 -xb",
                Category = "Services & Logs",
                Description = "Affiche les erreurs critiques depuis le dernier démarrage",
                IsSystem = true
            },
            new() {
                Id = "srv_tail_file",
                Title = "Suivre un fichier de log",
                CommandText = "tail -f -n {{Lignes:100}} {{Fichier:/var/log/syslog}}",
                Category = "Services & Logs",
                Description = "Affiche les dernières lignes d'un fichier et suit les ajouts",
                IsSystem = true
            },

            // ─── 4. Docker & Conteneurs ───
            new() {
                Id = "doc_ps",
                Title = "Conteneurs actifs",
                CommandText = "docker ps --format \"table {{.Names}}\\t{{.Status}}\\t{{.Ports}}\"",
                Category = "Docker & Conteneurs",
                Description = "Liste synthétique des conteneurs en cours d'exécution",
                IsSystem = true
            },
            new() {
                Id = "doc_stats",
                Title = "Statistiques conteneurs (CPU/RAM)",
                CommandText = "docker stats --no-stream",
                Category = "Docker & Conteneurs",
                Description = "Aperçu instantané des ressources consommées par chaque conteneur",
                IsSystem = true
            },
            new() {
                Id = "doc_logs",
                Title = "Logs d'un conteneur",
                CommandText = "docker logs -f --tail {{Lignes:100}} {{Conteneur}}",
                Category = "Docker & Conteneurs",
                Description = "Affiche et suit les logs de sortie d'un conteneur Docker",
                IsSystem = true
            },
            new() {
                Id = "doc_exec",
                Title = "Ouvrir un shell dans un conteneur",
                CommandText = "docker exec -it {{Conteneur}} {{Shell:sh}}",
                Category = "Docker & Conteneurs",
                Description = "Entre dans un conteneur en mode interactif",
                IsSystem = true
            },
            new() {
                Id = "doc_restart",
                Title = "Redémarrer un conteneur",
                CommandText = "docker restart {{Conteneur}}",
                Category = "Docker & Conteneurs",
                Description = "Redémarre le conteneur spécifié",
                IsSystem = true
            },
            new() {
                Id = "doc_prune",
                Title = "Nettoyage complet Docker",
                CommandText = "docker system prune -af",
                Category = "Docker & Conteneurs",
                Description = "Supprime tous les conteneurs, réseaux et images inutilisés",
                IsSystem = true
            },

            // ─── 5. Fichiers & Recherche ───
            new() {
                Id = "file_find_name",
                Title = "Rechercher par nom de fichier",
                CommandText = "find {{Dossier:.}} -name \"{{Motif:*}}\"",
                Category = "Fichiers & Recherche",
                Description = "Trouve les fichiers correspondant au motif de nom",
                IsSystem = true
            },
            new() {
                Id = "file_grep_text",
                Title = "Recherche de texte (Grep)",
                CommandText = "grep -rnI \"{{Texte}}\" {{Dossier:.}}",
                Category = "Fichiers & Recherche",
                Description = "Cherche récursivement une chaîne de texte dans les fichiers",
                IsSystem = true
            },
            new() {
                Id = "file_tar_gz",
                Title = "Créer une archive tar.gz",
                CommandText = "tar -czvf {{Archive:archive.tar.gz}} {{Cible}}",
                Category = "Fichiers & Recherche",
                Description = "Compresse un dossier ou fichier au format tar.gz",
                IsSystem = true
            },
            new() {
                Id = "file_untar",
                Title = "Extraire une archive tar.gz",
                CommandText = "tar -xzvf {{Archive}}",
                Category = "Fichiers & Recherche",
                Description = "Décompresse une archive tar.gz dans le dossier courant",
                IsSystem = true
            },
            new() {
                Id = "file_large_files",
                Title = "Fichiers volumineux (> 100 Mo)",
                CommandText = "find {{Dossier:/var}} -type f -size +100M -exec ls -lh {} +",
                Category = "Fichiers & Recherche",
                Description = "Recherche tous les fichiers de plus de 100 Mo",
                IsSystem = true
            },

            // ─── 6. Sécurité & Permissions ───
            new() {
                Id = "sec_last_logins",
                Title = "Dernières connexions au système",
                CommandText = "last -n 20",
                Category = "Sécurité & Utilisateurs",
                Description = "Liste les 20 dernières sessions de connexion utilisateur",
                IsSystem = true
            },
            new() {
                Id = "sec_failed_ssh",
                Title = "Échecs d'authentification SSH",
                CommandText = "grep \"Failed password\" /var/log/auth.log | tail -n 20",
                Category = "Sécurité & Utilisateurs",
                Description = "Affiche les 20 dernières tentatives SSH infructueuses",
                IsSystem = true
            },
            new() {
                Id = "sec_logged_users",
                Title = "Utilisateurs connectés actuellement",
                CommandText = "w",
                Category = "Sécurité & Utilisateurs",
                Description = "Montre qui est connecté et ce qu'ils exécutent",
                IsSystem = true
            },
            new() {
                Id = "sec_chown",
                Title = "Changer le propriétaire récursivement",
                CommandText = "sudo chown -R {{User}}:{{Group}} {{Chemin}}",
                Category = "Sécurité & Utilisateurs",
                Description = "Modifie l'utilisateur et le groupe propriétaire",
                IsSystem = true
            },
            new() {
                Id = "sec_chmod",
                Title = "Changer les droits récursivement",
                CommandText = "sudo chmod -R {{Droits:755}} {{Chemin}}",
                Category = "Sécurité & Utilisateurs",
                Description = "Applique de nouvelles permissions sur un répertoire",
                IsSystem = true
            },

            // ─── 7. Réseau - Cisco IOS / NX-OS ───
            new() {
                Id = "net_cisco_interfaces",
                Title = "État des interfaces IP (Cisco)",
                CommandText = "show ip interface brief",
                Category = "Réseau (Cisco IOS)",
                Description = "Affiche la liste des interfaces IP avec leur statut opérationnel, administratif et adresse",
                IsSystem = true
            },
            new() {
                Id = "net_cisco_if_status",
                Title = "État global des interfaces",
                CommandText = "show interfaces status",
                Category = "Réseau (Cisco IOS)",
                Description = "Vue compacte de l'état de tous les ports : statut, VLAN assigné, duplex, vitesse et type de média",
                IsSystem = true
            },
            new() {
                Id = "net_cisco_route",
                Title = "Table de routage (Cisco)",
                CommandText = "show ip route",
                Category = "Réseau (Cisco IOS)",
                Description = "Affiche la table de routage IPv4 complète (connectées, statiques, OSPF, BGP)",
                IsSystem = true
            },
            new() {
                Id = "net_cisco_run",
                Title = "Configuration active (Cisco)",
                CommandText = "show running-config",
                Category = "Réseau (Cisco IOS)",
                Description = "Affiche la configuration active en mémoire RAM",
                IsSystem = true
            },
            new() {
                Id = "net_cisco_vlan",
                Title = "VLANs & Trunks (Cisco)",
                CommandText = "show vlan brief",
                Category = "Réseau (Cisco IOS)",
                Description = "Affiche les VLANs configurés et les ports d'accès assignés",
                IsSystem = true
            },
            new() {
                Id = "net_cisco_mac",
                Title = "Table d'adresses MAC",
                CommandText = "show mac address-table",
                Category = "Réseau (Cisco IOS)",
                Description = "Affiche la table CAM avec les adresses MAC apprises, les ports associés et les VLANs",
                IsSystem = true
            },
            new() {
                Id = "net_cisco_cdp",
                Title = "Voisins CDP / LLDP (Cisco)",
                CommandText = "show cdp neighbors detail",
                Category = "Réseau (Cisco IOS)",
                Description = "Affiche les équipements adjacents découverts par CDP avec adresses IP et modèles",
                IsSystem = true
            },
            new() {
                Id = "net_cisco_etherchannel",
                Title = "Résumé EtherChannel / LACP",
                CommandText = "show etherchannel summary",
                Category = "Réseau (Cisco IOS)",
                Description = "Affiche l'état des agrégations de liens (LACP/PAgP) : groupes, ports membres et état opérationnel",
                IsSystem = true
            },
            new() {
                Id = "net_cisco_stp_summary",
                Title = "Résumé Spanning-Tree",
                CommandText = "show spanning-tree summary",
                Category = "Réseau (Cisco IOS)",
                Description = "Affiche un résumé de l'état STP/RSTP/MSTP (instances actives, ports forwarding/blocking)",
                IsSystem = true
            },
            new() {
                Id = "net_cisco_stp_blocked",
                Title = "Ports bloqués STP",
                CommandText = "show spanning-tree blockedports",
                Category = "Réseau (Cisco IOS)",
                Description = "Liste les ports actuellement bloqués par le Spanning-Tree pour identifier les boucles évitées",
                IsSystem = true
            },
            new() {
                Id = "net_cisco_transceiver",
                Title = "Diagnostics optiques SFP/DOM",
                CommandText = "show interfaces transceiver detail",
                Category = "Réseau (Cisco IOS)",
                Description = "Affiche les informations DOM des transceivers : température, tension, puissances optiques TX/RX",
                IsSystem = true
            },
            new() {
                Id = "net_cisco_poe",
                Title = "État Power over Ethernet (PoE)",
                CommandText = "show power inline",
                Category = "Réseau (Cisco IOS)",
                Description = "Affiche la consommation et l'alimentation PoE délivrée par port",
                IsSystem = true
            },
            new() {
                Id = "net_cisco_bgp_summary",
                Title = "Résumé des sessions BGP",
                CommandText = "show ip bgp summary",
                Category = "Réseau (Cisco IOS)",
                Description = "Affiche l'état des sessions BGP avec les pairs (AS, préfixes reçus, uptime)",
                IsSystem = true
            },
            new() {
                Id = "net_cisco_ospf_neighbor",
                Title = "Voisins OSPF",
                CommandText = "show ip ospf neighbor",
                Category = "Réseau (Cisco IOS)",
                Description = "Liste les routeurs OSPF adjacents et leur état de synchronisation (Full, 2-Way)",
                IsSystem = true
            },
            new() {
                Id = "net_cisco_eigrp_neighbors",
                Title = "Voisins EIGRP",
                CommandText = "show ip eigrp neighbors",
                Category = "Réseau (Cisco IOS)",
                Description = "Affiche les voisins EIGRP actifs, l'uptime, l'interface locale et le SRTT",
                IsSystem = true
            },
            new() {
                Id = "net_cisco_log_filter",
                Title = "Filtrer les logs système",
                CommandText = "show logging | include {{Filtre:ERROR}}",
                Category = "Réseau (Cisco IOS)",
                Description = "Affiche les entrées du journal d'événements correspondant au mot-clé ou motif spécifié",
                IsSystem = true
            },
            new() {
                Id = "net_cisco_save",
                Title = "Sauvegarder la configuration",
                CommandText = "copy running-config startup-config",
                Category = "Réseau (Cisco IOS)",
                Description = "Copie la configuration active vers la mémoire NVRAM persistante",
                IsSystem = true
            },

            // ─── 8. Réseau - Huawei VRP ───
            new() {
                Id = "net_huawei_interfaces",
                Title = "État des interfaces IP (Huawei)",
                CommandText = "display ip interface brief",
                Category = "Réseau (Huawei VRP)",
                Description = "Affiche le statut et les adresses IP de toutes les interfaces",
                IsSystem = true
            },
            new() {
                Id = "net_huawei_if_desc",
                Title = "Descriptions des interfaces",
                CommandText = "display interface description",
                Category = "Réseau (Huawei VRP)",
                Description = "Liste les interfaces avec leurs descriptions textuelles et statuts",
                IsSystem = true
            },
            new() {
                Id = "net_huawei_if_errors",
                Title = "Compteurs d'erreurs interfaces",
                CommandText = "display interface counters error",
                Category = "Réseau (Huawei VRP)",
                Description = "Affiche les statistiques d'erreurs (CRC, collisions, drops) par port",
                IsSystem = true
            },
            new() {
                Id = "net_huawei_route",
                Title = "Table de routage (Huawei)",
                CommandText = "display ip routing-table",
                Category = "Réseau (Huawei VRP)",
                Description = "Affiche les routes actives dans la table de routage FIB/RIB",
                IsSystem = true
            },
            new() {
                Id = "net_huawei_current",
                Title = "Configuration courante (Huawei)",
                CommandText = "display current-configuration",
                Category = "Réseau (Huawei VRP)",
                Description = "Affiche la configuration active du commutateur ou routeur Huawei",
                IsSystem = true
            },
            new() {
                Id = "net_huawei_vlan",
                Title = "Résumé des VLANs (Huawei)",
                CommandText = "display vlan summary",
                Category = "Réseau (Huawei VRP)",
                Description = "Affiche la liste des VLANs configurés",
                IsSystem = true
            },
            new() {
                Id = "net_huawei_mac",
                Title = "Table d'adresses MAC",
                CommandText = "display mac-address",
                Category = "Réseau (Huawei VRP)",
                Description = "Affiche la table d'adresses MAC apprises avec les ports et VLANs associés",
                IsSystem = true
            },
            new() {
                Id = "net_huawei_ethtrunk",
                Title = "Résumé Eth-Trunk (LACP)",
                CommandText = "display eth-trunk",
                Category = "Réseau (Huawei VRP)",
                Description = "Affiche l'état des agrégations de liens Eth-Trunk et de leurs ports membres",
                IsSystem = true
            },
            new() {
                Id = "net_huawei_lldp",
                Title = "Voisins LLDP (Huawei)",
                CommandText = "display lldp neighbor brief",
                Category = "Réseau (Huawei VRP)",
                Description = "Liste les voisins réseau découverts par le protocole LLDP",
                IsSystem = true
            },
            new() {
                Id = "net_huawei_transceiver_verbose",
                Title = "Diagnostics optiques globaux",
                CommandText = "display transceiver verbose",
                Category = "Réseau (Huawei VRP)",
                Description = "Affiche les informations détaillées et DOM de tous les modules optiques SFP/QSFP",
                IsSystem = true
            },
            new() {
                Id = "net_huawei_transceiver_if",
                Title = "Diagnostics optique SFP (port)",
                CommandText = "display transceiver interface {{Interface:GigabitEthernet0/0/1}} detail",
                Category = "Réseau (Huawei VRP)",
                Description = "Affiche les métriques DOM détaillées (puissance TX/RX, température) d'un port spécifique",
                IsSystem = true
            },
            new() {
                Id = "net_huawei_cpu",
                Title = "Utilisation du CPU",
                CommandText = "display cpu-usage",
                Category = "Réseau (Huawei VRP)",
                Description = "Affiche le taux d'utilisation du processeur par composant",
                IsSystem = true
            },
            new() {
                Id = "net_huawei_bgp_peer",
                Title = "Voisins BGP",
                CommandText = "display bgp peer",
                Category = "Réseau (Huawei VRP)",
                Description = "Affiche l'état des sessions BGP configurées et le nombre de routes échangées",
                IsSystem = true
            },
            new() {
                Id = "net_huawei_ospf_peer",
                Title = "Voisins OSPF",
                CommandText = "display ospf peer brief",
                Category = "Réseau (Huawei VRP)",
                Description = "Affiche une vue synthétique des adjacences OSPF et de leur état",
                IsSystem = true
            },
            new() {
                Id = "net_huawei_save",
                Title = "Sauvegarder la configuration",
                CommandText = "save",
                Category = "Réseau (Huawei VRP)",
                Description = "Sauvegarde la configuration courante dans la mémoire Flash de démarrage",
                IsSystem = true
            },

            // ─── 9. Réseau - Juniper Junos ───
            new() {
                Id = "net_junos_terse",
                Title = "État des interfaces (Junos)",
                CommandText = "show interfaces terse",
                Category = "Réseau (Juniper Junos)",
                Description = "Affiche la liste concise des interfaces physiques/logiques et adresses",
                IsSystem = true
            },
            new() {
                Id = "net_junos_route",
                Title = "Table de routage (Junos)",
                CommandText = "show route",
                Category = "Réseau (Juniper Junos)",
                Description = "Affiche les tables de routage inet.0 et inet6.0",
                IsSystem = true
            },
            new() {
                Id = "net_junos_config",
                Title = "Configuration affichée (Junos)",
                CommandText = "show configuration | display set",
                Category = "Réseau (Juniper Junos)",
                Description = "Affiche la configuration active sous forme de commandes set faciles à relire",
                IsSystem = true
            },
            new() {
                Id = "net_junos_mac",
                Title = "Table de commutation MAC",
                CommandText = "show ethernet-switching table",
                Category = "Réseau (Juniper Junos)",
                Description = "Affiche la table d'adresses MAC de niveau 2 par VLAN et interface logique",
                IsSystem = true
            },
            new() {
                Id = "net_junos_chassis",
                Title = "État du matériel & Alarmes (Junos)",
                CommandText = "show chassis alarms",
                Category = "Réseau (Juniper Junos)",
                Description = "Vérifie les alarmes matérielles et environnementales actives sur le châssis",
                IsSystem = true
            },
            new() {
                Id = "net_junos_chassis_hw",
                Title = "Détail matériel châssis",
                CommandText = "show chassis hardware detail",
                Category = "Réseau (Juniper Junos)",
                Description = "Inventaire matériel complet : FPC, PIC, modules SFP, numéros de série et versions",
                IsSystem = true
            },
            new() {
                Id = "net_junos_optics",
                Title = "Diagnostics optiques SFP",
                CommandText = "show interfaces diagnostics optics {{Interface:ge-0/0/0}}",
                Category = "Réseau (Juniper Junos)",
                Description = "Affiche la température, tension et puissance laser TX/RX pour un port optique",
                IsSystem = true
            },
            new() {
                Id = "net_junos_bgp_summary",
                Title = "Résumé des sessions BGP",
                CommandText = "show bgp summary",
                Category = "Réseau (Juniper Junos)",
                Description = "Affiche l'état des pairs BGP, les routes reçues/actives et l'état des sessions",
                IsSystem = true
            },
            new() {
                Id = "net_junos_ospf_neighbor",
                Title = "Voisins OSPF",
                CommandText = "show ospf neighbor",
                Category = "Réseau (Juniper Junos)",
                Description = "Affiche les adjacences de routage OSPF et l'état des voisins",
                IsSystem = true
            },
            new() {
                Id = "net_junos_compare",
                Title = "Comparer la configuration candidate",
                CommandText = "show | compare",
                Category = "Réseau (Juniper Junos)",
                Description = "Affiche le diff entre la configuration candidate et la configuration active",
                IsSystem = true
            },
            new() {
                Id = "net_junos_commit_check",
                Title = "Vérifier la configuration (Commit Check)",
                CommandText = "commit check",
                Category = "Réseau (Juniper Junos)",
                Description = "Valide la syntaxe et la cohérence de la configuration sans l'appliquer",
                IsSystem = true
            },
            new() {
                Id = "net_junos_rollback",
                Title = "Restaurer une configuration (Rollback)",
                CommandText = "rollback {{Version:1}}",
                Category = "Réseau (Juniper Junos)",
                Description = "Charge une version archivée antérieure de la configuration en mode édition",
                IsSystem = true
            },

            // ─── 10. Réseau - MikroTik RouterOS ───
            new() {
                Id = "net_mikrotik_addr",
                Title = "Adresses IP (MikroTik)",
                CommandText = "/ip address print",
                Category = "Réseau (MikroTik)",
                Description = "Liste toutes les adresses IP assignées par interface",
                IsSystem = true
            },
            new() {
                Id = "net_mikrotik_route",
                Title = "Routes IP (MikroTik)",
                CommandText = "/ip route print",
                Category = "Réseau (MikroTik)",
                Description = "Affiche la table de routage active avec passerelles et distances",
                IsSystem = true
            },
            new() {
                Id = "net_mikrotik_fw_filter",
                Title = "Règles Pare-feu (Filter)",
                CommandText = "/ip firewall filter print",
                Category = "Réseau (MikroTik)",
                Description = "Affiche les règles de filtrage IPv4 (input/forward/output) avec compteurs de hits",
                IsSystem = true
            },
            new() {
                Id = "net_mikrotik_fw_nat",
                Title = "Règles Pare-feu (NAT)",
                CommandText = "/ip firewall nat print",
                Category = "Réseau (MikroTik)",
                Description = "Affiche les règles de translation d'adresses (srcnat/masquerade/dstnat)",
                IsSystem = true
            },
            new() {
                Id = "net_mikrotik_fw_conn",
                Title = "Sessions actives (Conntrack)",
                CommandText = "/ip firewall connection print",
                Category = "Réseau (MikroTik)",
                Description = "Affiche la table des connexions actives suivies par le pare-feu",
                IsSystem = true
            },
            new() {
                Id = "net_mikrotik_if_stats",
                Title = "Statistiques des interfaces",
                CommandText = "/interface print stats",
                Category = "Réseau (MikroTik)",
                Description = "Affiche les statistiques de trafic en temps réel (RX/TX bytes, packets, drops, errors)",
                IsSystem = true
            },
            new() {
                Id = "net_mikrotik_eth_monitor",
                Title = "Surveillance de port Ethernet",
                CommandText = "/interface ethernet monitor {{Port:ether1}} once",
                Category = "Réseau (MikroTik)",
                Description = "Affiche la vitesse négociée, le duplex et l'état physique du lien Ethernet",
                IsSystem = true
            },
            new() {
                Id = "net_mikrotik_ping",
                Title = "Test de connectivité (Ping)",
                CommandText = "/tool ping {{Cible:8.8.8.8}}",
                Category = "Réseau (MikroTik)",
                Description = "Envoie des requêtes ICMP Echo vers la cible et affiche la latence et pertes",
                IsSystem = true
            },
            new() {
                Id = "net_mikrotik_torch",
                Title = "Analyseur de trafic en direct (Torch)",
                CommandText = "/tool torch {{Interface:ether1}}",
                Category = "Réseau (MikroTik)",
                Description = "Surveille en temps réel les flux réseau (IPs source/dest, protocoles, débits)",
                IsSystem = true
            },
            new() {
                Id = "net_mikrotik_traceroute",
                Title = "Traceroute (MikroTik)",
                CommandText = "/tool traceroute {{Cible:8.8.8.8}}",
                Category = "Réseau (MikroTik)",
                Description = "Trace la route réseau vers une cible et affiche les temps de chaque saut",
                IsSystem = true
            },
            new() {
                Id = "net_mikrotik_export",
                Title = "Exporter configuration compacte (MikroTik)",
                CommandText = "/export compact",
                Category = "Réseau (MikroTik)",
                Description = "Exporte la configuration courante du routeur sous forme de script compact",
                IsSystem = true
            },

            // ─── 11. Réseau - Fortinet FortiOS ───
            new() {
                Id = "net_fortinet_sys_status",
                Title = "État général du système (FortiGate)",
                CommandText = "get system status",
                Category = "Réseau (Fortinet FortiOS)",
                Description = "Affiche le modèle, la version FortiOS, l'état HA, l'uptime et les licences",
                IsSystem = true
            },
            new() {
                Id = "net_fortinet_sys_perf",
                Title = "Performances système (CPU / RAM / Sessions)",
                CommandText = "get system performance status",
                Category = "Réseau (Fortinet FortiOS)",
                Description = "Statistiques de performance en temps réel (CPU, mémoire, sessions actives et débit)",
                IsSystem = true
            },
            new() {
                Id = "net_fortinet_session_list",
                Title = "Liste des sessions actives",
                CommandText = "diagnose sys session list",
                Category = "Réseau (Fortinet FortiOS)",
                Description = "Affiche les sessions réseau actives traversant le pare-feu avec adresses et ports",
                IsSystem = true
            },
            new() {
                Id = "net_fortinet_sniffer",
                Title = "Capture de paquets (Sniffer)",
                CommandText = "diagnose sniffer packet {{Interface:any}} '{{Filtre:host 8.8.8.8}}' 4 10",
                Category = "Réseau (Fortinet FortiOS)",
                Description = "Capture et affiche les paquets réseau en temps réel avec filtre BPF",
                IsSystem = true
            },
            new() {
                Id = "net_fortinet_ipsec_summary",
                Title = "Résumé des tunnels IPsec",
                CommandText = "get vpn ipsec tunnel summary",
                Category = "Réseau (Fortinet FortiOS)",
                Description = "Affiche l'état condensé de tous les tunnels VPN IPsec (passerelles et état up/down)",
                IsSystem = true
            },
            new() {
                Id = "net_fortinet_vpn_tunnels",
                Title = "Diagnostic des tunnels VPN",
                CommandText = "diagnose vpn tunnel list",
                Category = "Réseau (Fortinet FortiOS)",
                Description = "Détails techniques sur les négociations IKE/IPsec, SPI et compteurs de trafic",
                IsSystem = true
            },
            new() {
                Id = "net_fortinet_arp",
                Title = "Table ARP (FortiGate)",
                CommandText = "get system arp",
                Category = "Réseau (Fortinet FortiOS)",
                Description = "Affiche la table de résolution ARP avec adresses IP, MAC et interfaces associées",
                IsSystem = true
            },
            new() {
                Id = "net_fortinet_route",
                Title = "Table de routage complète",
                CommandText = "get router info routing-table all",
                Category = "Réseau (Fortinet FortiOS)",
                Description = "Affiche la table de routage complète (routes statiques, dynamiques et connectées)",
                IsSystem = true
            },

            // ─── 12. Réseau - Arista EOS ───
            new() {
                Id = "net_arista_if_status",
                Title = "État des interfaces (Arista)",
                CommandText = "show interfaces status",
                Category = "Réseau (Arista EOS)",
                Description = "Vue synthétique des interfaces : port, description, statut, VLAN, duplex et vitesse",
                IsSystem = true
            },
            new() {
                Id = "net_arista_transceiver",
                Title = "Informations transceivers (Arista)",
                CommandText = "show interfaces transceiver",
                Category = "Réseau (Arista EOS)",
                Description = "Affiche les données DOM (température, tension, puissance TX/RX) pour chaque port SFP/QSFP",
                IsSystem = true
            },
            new() {
                Id = "net_arista_mlag",
                Title = "État du MLAG (Arista)",
                CommandText = "show mlag",
                Category = "Réseau (Arista EOS)",
                Description = "Affiche l'état du Multi-Chassis Link Aggregation, le peer-link et la synchronisation",
                IsSystem = true
            },
            new() {
                Id = "net_arista_lag",
                Title = "Résumé Port-Channel",
                CommandText = "show port-channel summary",
                Category = "Réseau (Arista EOS)",
                Description = "Résumé des canaux d'agrégation (LACP), des ports membres et de leur état",
                IsSystem = true
            },
            new() {
                Id = "net_arista_lldp",
                Title = "Voisins LLDP (Arista)",
                CommandText = "show lldp neighbors",
                Category = "Réseau (Arista EOS)",
                Description = "Affiche les équipements adjacents découverts via LLDP avec ports locaux et distants",
                IsSystem = true
            },
            new() {
                Id = "net_arista_bgp_summary",
                Title = "Résumé BGP (Arista)",
                CommandText = "show ip bgp summary",
                Category = "Réseau (Arista EOS)",
                Description = "Affiche l'état des sessions BGP, le nombre de préfixes et la disponibilité des pairs",
                IsSystem = true
            },
            new() {
                Id = "net_arista_ip_route",
                Title = "Table de routage IP (Arista)",
                CommandText = "show ip route",
                Category = "Réseau (Arista EOS)",
                Description = "Affiche la table de routage IPv4 globale avec passerelles et métriques",
                IsSystem = true
            },
            new() {
                Id = "net_arista_version",
                Title = "Version système EOS",
                CommandText = "show version",
                Category = "Réseau (Arista EOS)",
                Description = "Affiche la version logicielle d'EOS, le modèle matériel, l'uptime et le numéro de série",
                IsSystem = true
            },

            // ─── 13. Réseau - ArubaOS / HP ProCurve ───
            new() {
                Id = "net_aruba_running_config",
                Title = "Configuration active (Aruba/HP)",
                CommandText = "show running-config",
                Category = "Réseau (ArubaOS / HP)",
                Description = "Affiche la configuration active du commutateur Aruba/HP ProCurve",
                IsSystem = true
            },
            new() {
                Id = "net_aruba_config",
                Title = "Configuration enregistrée (Aruba/HP)",
                CommandText = "show config",
                Category = "Réseau (ArubaOS / HP)",
                Description = "Affiche la configuration enregistrée en mémoire non-volatile (startup-config)",
                IsSystem = true
            },
            new() {
                Id = "net_aruba_interfaces",
                Title = "État des interfaces (Aruba/HP)",
                CommandText = "show interfaces brief",
                Category = "Réseau (ArubaOS / HP)",
                Description = "Affiche le statut, le débit et le mode de chaque port",
                IsSystem = true
            },
            new() {
                Id = "net_aruba_ip",
                Title = "Configuration IP & Passerelle (Aruba/HP)",
                CommandText = "show ip",
                Category = "Réseau (ArubaOS / HP)",
                Description = "Affiche les adresses IPv4/IPv6 et la passerelle par défaut configurées",
                IsSystem = true
            },
            new() {
                Id = "net_aruba_vlans",
                Title = "Liste des VLANs (Aruba/HP)",
                CommandText = "show vlans",
                Category = "Réseau (ArubaOS / HP)",
                Description = "Affiche les identifiants et noms des VLANs configurés",
                IsSystem = true
            },
            new() {
                Id = "net_aruba_vlan_ports",
                Title = "Affectation des ports VLAN (Aruba/HP)",
                CommandText = "show vlans ports all",
                Category = "Réseau (ArubaOS / HP)",
                Description = "Affiche le statut Tagged/Untagged de chaque port par VLAN",
                IsSystem = true
            },
            new() {
                Id = "net_aruba_lldp",
                Title = "Voisins LLDP découverts (Aruba/HP)",
                CommandText = "show lldp info remote-device",
                Category = "Réseau (ArubaOS / HP)",
                Description = "Liste détaillée des équipements distants découverts via LLDP",
                IsSystem = true
            },
            new() {
                Id = "net_aruba_cdp",
                Title = "Voisins CDP (Aruba/HP)",
                CommandText = "show cdp neighbor-info",
                Category = "Réseau (ArubaOS / HP)",
                Description = "Affiche les informations des voisins Cisco/Aruba découverts par CDP",
                IsSystem = true
            },
            new() {
                Id = "net_aruba_mac",
                Title = "Table des adresses MAC (Aruba/HP)",
                CommandText = "show mac-address",
                Category = "Réseau (ArubaOS / HP)",
                Description = "Affiche la table de commutation MAC par port et VLAN",
                IsSystem = true
            },
            new() {
                Id = "net_aruba_system",
                Title = "Informations système & Firmware (Aruba/HP)",
                CommandText = "show system-information",
                Category = "Réseau (ArubaOS / HP)",
                Description = "Affiche le modèle, numéro de série, version logicielle et uptime",
                IsSystem = true
            },
            new() {
                Id = "net_aruba_flash",
                Title = "Images Flash & Boot (Aruba/HP)",
                CommandText = "show flash",
                Category = "Réseau (ArubaOS / HP)",
                Description = "Affiche les images primaires/secondaires du firmware en mémoire Flash",
                IsSystem = true
            },
            new() {
                Id = "net_aruba_log",
                Title = "Journaux d'événements (Aruba/HP)",
                CommandText = "show logging -r",
                Category = "Réseau (ArubaOS / HP)",
                Description = "Affiche les derniers journaux système du commutateur en ordre inverse",
                IsSystem = true
            },
            new() {
                Id = "net_aruba_write_memory",
                Title = "Sauvegarder la configuration (Aruba/HP)",
                CommandText = "write memory",
                Category = "Réseau (ArubaOS / HP)",
                Description = "Sauvegarde la configuration courante en mémoire Flash permanente",
                IsSystem = true
            }
        };
    }
}

