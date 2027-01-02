#!/usr/bin/env bash
# The Moodle test lab: real Moodle sites with made-up people and records, and what a move of them has to give.
#
#   ./lab.sh up 4.5            installs a Moodle, seeds it, writes its backups and its expected answers, and leaves it running
#   ./lab.sh down 4.5          removes it
#   ./lab.sh export 4.5        makes a package of the running site and keeps it in site-packages/4.5
#   ./lab.sh week 5.3          adds a week of activity to the running site, and keeps the next package in site-packages/5.3-week
#   ./lab.sh all               does "up" and "down" for every version, one after another
#   ./lab.sh shell 4.5         opens a shell in the Moodle container
#
# Options: --db mariadb|postgres (each version has a default), --prefix abc_ (the table prefix, mdl_ by default).
# The Moodle sources are downloaded once into $MOODLE_LAB_CACHE (~/.cache/crestapps-moodle-lab by default).
# The results go to output/<version>-<database>/. Every version and database has to give the records of expected.json.
set -euo pipefail
cd "$(dirname "$0")"

usage() { sed -n '2,13p' "$0" | sed 's/^# \{0,1\}//'; exit 2; }

command="${1:-}"; shift || usage
version=""; db=""; prefix="mdl_"

while [ $# -gt 0 ]; do
  case "$1" in
    --db) db="$2"; shift 2 ;;
    --prefix) prefix="$2"; shift 2 ;;
    *) version="$1"; shift ;;
  esac
done

cache="${MOODLE_LAB_CACHE:-$HOME/.cache/crestapps-moodle-lab}"

configure() {
  # Each version on the PHP it supports, and by default one version on each kind of database.
  case "$version" in
    4.1) branch=401; export LAB_PHP=8.1-bullseye; default_db=mariadb; export LAB_MARIADB=10.11 ;;
    4.5) branch=405; export LAB_PHP=8.3-bookworm; default_db=postgres; export LAB_MARIADB=10.11 ;;
    5.3) branch=503; export LAB_PHP=8.4-bookworm; default_db=mariadb; export LAB_MARIADB=11.4 ;;
    *) echo "Choose a version: 4.1, 4.5 or 5.3." >&2; exit 2 ;;
  esac

  LAB_DB="${db:-$default_db}"; export LAB_DB
  case "$LAB_DB" in
    mariadb) export LAB_DBTYPE=mariadb ;;
    postgres) export LAB_DBTYPE=pgsql ;;
    *) echo "Choose a database: mariadb or postgres." >&2; exit 2 ;;
  esac

  export LAB_PREFIX="$prefix" LAB_SOURCE="$cache/moodle-$version" LAB_OUTPUT="$PWD/output/$version-$LAB_DB"
  # From 5.1 Moodle keeps its code under public/.
  if [ "$branch" -ge 501 ]; then export LAB_SETUP=/var/www/html/public/lib/setup.php LAB_PUBLIC=public/; else export LAB_SETUP=/var/www/html/lib/setup.php LAB_PUBLIC=; fi
  compose=(docker compose -p "moodle-lab-${version//./}-$LAB_DB" --profile "$LAB_DB")
}

download() {
  [ -d "$LAB_SOURCE" ] && return
  mkdir -p "$LAB_SOURCE.part"
  curl -fsSL "https://packaging.moodle.org/stable$branch/moodle-latest-$branch.tgz" | tar xz -C "$LAB_SOURCE.part" --strip-components=1
  mv "$LAB_SOURCE.part" "$LAB_SOURCE"
}

moodle() { "${compose[@]}" exec -T -u www-data moodle "$@"; }

up() {
  download
  rm -rf "$LAB_OUTPUT"; mkdir -p "$LAB_OUTPUT"; chmod 777 "$LAB_OUTPUT"
  "${compose[@]}" up -d --wait "$LAB_DB" moodle
  "${compose[@]}" exec -T moodle bash -c 'mkdir -p /var/www/moodledata /var/www/phpunitdata && chown www-data /var/www/moodledata /var/www/phpunitdata'
  moodle php admin/cli/install_database.php --agree-license --lang=en --adminuser=admin --adminpass=Lab-password-1 --adminemail=admin@lab.test --fullname='Moodle lab' --shortname=lab > "$LAB_OUTPUT/install.log"
  moodle php /lab/seed/seed.php --root="/var/www/html/$LAB_PUBLIC"
  moodle php /lab/seed/answers.php > "$LAB_OUTPUT/answers.json"
  moodle php /lab/seed/extras.php
  moodle php /lab/seed/backup.php --destination=/lab/output


  if diff -u expected.json "$LAB_OUTPUT/answers.json"; then
    echo "Done: $LAB_OUTPUT holds the expected records."
  else
    echo "The records of $LAB_OUTPUT are not the expected ones (see above). After a wanted change of the seed, copy its answers.json over expected.json." >&2
    return 1
  fi
}

# Runs the exporter inside Moodle's container, as the web server's user and with an account that can only read.
# With an earlier package, the new one leaves the files out that the earlier one has.
export_site() {
  local folder="$PWD/site-packages/$1" earlier="${2:-}" exporter="$LAB_OUTPUT/exporter" reader="moodle_reader" after=()
  dotnet publish ../../utilities/CrestApps.OrchardCore.MoodleExporter -c Release -r linux-x64 -v q -nologo -o "$exporter"

  if [ "$LAB_DB" = postgres ]; then
    "${compose[@]}" exec -T postgres psql -q -U moodle moodle -c "DROP OWNED BY $reader; DROP ROLE $reader" > /dev/null 2>&1 || true
    "${compose[@]}" exec -T postgres psql -q -U moodle moodle -c "CREATE ROLE $reader LOGIN PASSWORD 'reader'; GRANT USAGE ON SCHEMA public TO $reader; GRANT SELECT ON ALL TABLES IN SCHEMA public TO $reader"
  else
    "${compose[@]}" exec -T mariadb mariadb -uroot -pmoodle -e "CREATE OR REPLACE USER $reader IDENTIFIED BY 'reader'; GRANT SELECT ON moodle.* TO $reader"
  fi

  "${compose[@]}" cp "$exporter/moodle-exporter" moodle:/tmp/moodle-exporter
  moodle rm -rf /tmp/site-package

  if [ -n "$earlier" ]; then
    "${compose[@]}" cp "$PWD/site-packages/$earlier/." moodle:/tmp/earlier-package
    after=(--after "/tmp/earlier-package/$(cd "site-packages/$earlier" && ls ./*.moodle.json)")
  fi

  "${compose[@]}" exec -T -u www-data -e MOODLE_DB_PASSWORD=reader moodle /tmp/moodle-exporter --moodle /var/www/html \
    --db-type "$LAB_DBTYPE" --db-host "$LAB_DB" --db-prefix "$prefix" --db-user "$reader" --output /tmp/site-package "${after[@]}" --yes < /dev/null

  rm -rf "$folder"; mkdir -p "$folder"
  "${compose[@]}" exec -T moodle tar cf - -C /tmp/site-package . | tar xf - -C "$folder" --no-same-permissions --no-same-owner
  chmod 755 "$folder"; chmod 644 "$folder"/*
}

down() { "${compose[@]}" down -v --remove-orphans; }

case "$command" in
  up) configure; up ;;
  export) configure; export_site "$version" ;;
  week) configure; moodle php /lab/seed/week.php; export_site "$version-week" "$version" ;;
  down) configure; down ;;
  shell) configure; "${compose[@]}" exec -u www-data moodle bash ;;
  all) for version in 4.1 4.5 5.3; do configure; up; down; done ;;
  *) usage ;;
esac
