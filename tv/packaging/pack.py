#!/usr/bin/env python3
"""Assemble a hybrid .wgt: a web launcher plus a .NET service in one package.

Layout (as produced by the Tizen tools for a web app with a service dependency):
  config.xml, tizen-manifest.xml, bin/, shared/, *.deps.json   at the root
  res/wgt/                                                     the web app

The service comes from its own build (a .tpk); its signatures are dropped. License
texts go in res/wgt/licenses/. The result is unsigned: the installer signs it for the TV.

Before writing anything it checks that:
  - the launcher config, the service manifest, package.json and VERSION carry one
    version, and the launcher and service DLL are stamped with it;
  - every production npm dependency and every bundled .NET assembly has its license
    text in the package, and the bundled license texts match the NuGet packages;
  - a release contains no development-only code or settings.

A release package cannot open network connections from the launcher, and its content
security policy allows no requests. --report-url makes a development package that may
post measurements to that address, and to nowhere else.
"""
import argparse
import html
import json
import re
import sys
import zipfile
from pathlib import Path
from urllib.parse import urlsplit
import xml.etree.ElementTree as ET

SIGNATURES = {"author-signature.xml", "signature1.xml"}
W3C = "http://www.w3.org/ns/widgets"
TIZEN = "http://tizen.org/ns/widgets"
PACKAGES = "http://tizen.org/ns/packages"
SERVICE_DLL = "bin/LightFlowSync.Service.dll"
# Bundled .NET assemblies and the license text that covers each. Light Flow Sync's
# own assemblies are covered by the project's LICENSE.
OWN_ASSEMBLIES = {"LightFlowSync.Service.dll", "LightFlowSync.Core.dll"}
ASSEMBLY_LICENSES = {
    "LightFlowSync.Json.dll": "Json.NET.txt",
    "BouncyCastle.Cryptography.dll": "BouncyCastle.txt",    # BouncyCastle.Cryptography
}
# Bundled assemblies renamed at build time, by their name in the NuGet package.
RENAMED = {"LightFlowSync.Json.dll": "Newtonsoft.Json.dll"}
# Strings only development builds may contain: the self-test clock, the report
# endpoint and its test patterns, build-time variables, and the browser mock's data.
DEV_ONLY = ["clock_offset_minutes", "/report", "/patterns/", "VITE_", "mockbridge"]
PROJECT_LICENSE = "LightFlowSync-LICENSE.txt"


def fail(message):
    sys.exit("pack.py: " + message)


def merged_config(config_text, service_manifest):
    """The root config.xml: the web config plus the service's privileges."""
    have = set(re.findall(r'<tizen:privilege name="([^"]+)"', config_text))
    wanted = [p.text.strip() for p in ET.fromstring(service_manifest).iter("{%s}privilege" % PACKAGES)]
    extra = "".join('   <tizen:privilege name="%s"></tizen:privilege>\n' % p for p in wanted if p not in have)
    return config_text.replace("</widget>", extra + "</widget>")


def development_config(config, report_url):
    """Lets a development launcher reach the report address: network access and CSP."""
    parts = urlsplit(report_url)
    if parts.scheme not in ("http", "https") or not parts.netloc:
        fail("--report-url must be an http(s) address, not %r" % report_url)
    origin = "%s://%s" % (parts.scheme, parts.netloc)
    csp = re.search(r"<tizen:content-security-policy>([^<]*)</tizen:content-security-policy>", config)
    if not csp:
        fail("config.xml has no content security policy")
    # Measurements are posted there and the test patterns are played from there.
    policy = csp.group(1).replace("connect-src 'none'", "connect-src " + origin) + "; media-src " + origin
    config = config.replace(csp.group(0), "<tizen:content-security-policy>%s</tizen:content-security-policy>" % policy)
    return config.replace("</widget>", '   <access origin="%s" subdomains="false"></access>\n'
                          '   <tizen:privilege name="http://tizen.org/privilege/internet"></tizen:privilege>\n</widget>'
                          % origin)


def check_release_config(config):
    if "<access" in config:
        fail("config.xml grants network access; release packages must not")
    csp = re.search(r"<tizen:content-security-policy>([^<]*)</tizen:content-security-policy>", config)
    if not csp or "connect-src 'none'" not in csp.group(1):
        fail("config.xml must carry a content security policy with connect-src 'none'")


def policy_parts(policy):
    return sorted(" ".join(part.split()) for part in policy.split(";") if part.strip())


def check_page_policy(index_html, config):
    """The launcher page carries the same policy as config.xml (vite.config.ts writes it)."""
    page = re.search(r'<meta http-equiv="Content-Security-Policy" content="([^"]*)"', index_html)
    if not page:
        fail("index.html has no Content-Security-Policy meta; build the launcher with vite build")
    widget = re.search(r"<tizen:content-security-policy>([^<]*)</tizen:content-security-policy>", config)
    page_policy = html.unescape(page.group(1))
    if policy_parts(page_policy) != policy_parts(widget.group(1)):
        fail("index.html policy %r differs from config.xml policy %r" % (page_policy, widget.group(1)))


def license_texts(folders):
    texts = {}
    for folder in folders:
        for path in sorted(folder.glob("*.txt")):
            texts[path.name] = path.read_text(encoding="utf-8")
    return texts


def covered_packages(texts):
    """npm packages named on a 'Packages:' line at the top of a license text."""
    covered = set()
    for text in texts.values():
        for line in text.splitlines()[:5]:
            if line.startswith("Packages:"):
                covered.update(name.strip() for name in line[len("Packages:"):].split(","))
    return covered


def production_packages(lockfile):
    lock = json.loads(lockfile.read_text(encoding="utf-8"))
    names = set()
    for key, info in lock.get("packages", {}).items():
        if key.startswith("node_modules/") and not info.get("dev") and not info.get("devOptional"):
            names.add(key.split("node_modules/")[-1])
    return names


def normalised(text):
    return " ".join(text.replace("*", "").split())


def check_nuget_licenses(assets_files, dlls, texts):
    """Each NuGet package whose assembly is bundled and that carries a license file
    has its copyright lines in a bundled text, so a package update cannot leave a
    stale notice."""
    shipped = normalised(" ".join(texts.values()))
    wanted = {RENAMED.get(dll, dll) for dll in dlls}
    libraries, folders = {}, []
    for assets_file in assets_files:
        if not assets_file.exists():
            fail("%s is missing; build the service first" % assets_file)
        assets = json.loads(assets_file.read_text(encoding="utf-8"))
        folders += [Path(folder) for folder in assets.get("packageFolders", {})]
        libraries.update(assets.get("libraries", {}))
    for name, library in sorted(libraries.items()):
        if library.get("type") != "package":
            continue
        if not any(Path(file).name in wanted for file in library.get("files", [])):
            continue
        for folder in folders:
            package = folder / library["path"]
            for candidate in sorted(package.glob("LICENSE*")) + sorted(package.glob("License*")):
                for line in candidate.read_text(encoding="utf-8", errors="replace").splitlines():
                    if "Copyright" in line and normalised(line) not in shipped:
                        fail("%s: its license line %r is in no bundled license text" % (name, line.strip()))


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--service-tpk", type=Path, required=True)
    ap.add_argument("--web", type=Path, required=True, help="built web app (index.html, assets/)")
    ap.add_argument("--config", type=Path, required=True)
    ap.add_argument("--icon", type=Path, required=True)
    ap.add_argument("--licenses", type=Path, action="append", default=[], help="folder of license texts (repeatable)")
    ap.add_argument("--project-license", type=Path, required=True, help="the project's own LICENSE")
    ap.add_argument("--lockfile", type=Path, required=True, help="the launcher's package-lock.json")
    ap.add_argument("--package-json", type=Path, required=True, help="the launcher's package.json")
    ap.add_argument("--assets", type=Path, action="append",
                    help="a NuGet project.assets.json (repeatable; default: the service's and the engine's)")
    ap.add_argument("--version", required=True, help="the contents of VERSION")
    ap.add_argument("--app-version", required=True, help="the version the launcher and service show")
    ap.add_argument("--report-url", help="development only: the address measurements are posted to")
    ap.add_argument("--out", type=Path, required=True)
    args = ap.parse_args()
    release = not args.report_url

    version, app_version = args.version.strip(), args.app_version.strip()
    if not re.fullmatch(r"\d+\.\d+\.\d+", version):
        fail("VERSION must look like 1.2.3, not %r" % version)
    if app_version != (version if release else version + "-dev"):
        fail("app version %s does not fit VERSION %s for a %s build"
             % (app_version, version, "release" if release else "development"))

    config = args.config.read_text(encoding="utf-8")
    if release:
        check_release_config(config)
    else:
        config = development_config(config, args.report_url)
    widget = ET.fromstring(config)
    app = widget.find("{%s}application" % TIZEN)
    package = app.get("package")
    if not re.fullmatch(r"[A-Za-z0-9]{10}", package or ""):
        fail("config.xml: the package id must be 10 letters or digits")
    if widget.get("version") != version:
        fail("config.xml version %s is not VERSION %s" % (widget.get("version"), version))
    package_json = json.loads(args.package_json.read_text(encoding="utf-8")).get("version")
    if package_json != version:
        fail("package.json version %s is not VERSION %s" % (package_json, version))

    entries = {}
    with zipfile.ZipFile(args.service_tpk) as tpk:
        manifest = tpk.read("tizen-manifest.xml").decode("utf-8")
        root = ET.fromstring(manifest)
        if root.get("package") != package or root.get("version") != version:
            fail("service manifest %s %s does not match config.xml %s %s"
                 % (root.get("package"), root.get("version"), package, version))
        for svc in root.iter("{%s}service-application" % PACKAGES):
            if not svc.get("appid", "").startswith(package + "."):
                fail("service id %s is not inside package %s" % (svc.get("appid"), package))
            if "bin/" + svc.get("exec", "") != SERVICE_DLL:
                fail("the service runs %s, expected %s" % (svc.get("exec"), SERVICE_DLL))
        for info in tpk.infolist():
            if info.is_dir() or info.filename in SIGNATURES:
                continue
            entries[info.filename] = tpk.read(info)
    if SERVICE_DLL not in entries:
        fail("the service package has no %s" % SERVICE_DLL)

    entries["config.xml"] = merged_config(config, manifest).encode("utf-8")
    entries["res/wgt/config.xml"] = config.encode("utf-8")
    entries["res/wgt/icon.png"] = args.icon.read_bytes()
    # Installers that list the package (Apps2Samsung's signed lists) read the icon the root
    # config.xml names from the package root, so it is there too.
    entries["icon.png"] = entries["res/wgt/icon.png"]
    for path in sorted(args.web.rglob("*")):
        if path.is_file():
            entries["res/wgt/" + path.relative_to(args.web).as_posix()] = path.read_bytes()
    if "res/wgt/index.html" not in entries or "res/wgt/assets/app.js" not in entries:
        fail("the web folder has no index.html or assets/app.js")
    check_page_policy(entries["res/wgt/index.html"].decode("utf-8"), config)

    # One version everywhere: the service reports it through its informational
    # version, the launcher compares it with its own.
    service, launcher = entries[SERVICE_DLL], entries["res/wgt/assets/app.js"]
    if app_version.encode("utf-8") not in service:
        fail("%s is not stamped with version %s" % (SERVICE_DLL, app_version))
    # The bundler may quote the string with ", ' or `.
    if not any((q + app_version + q).encode("utf-8") in launcher for q in "\"'`"):
        fail("the launcher is not built with version %s" % app_version)
    if release and (version + "-dev").encode("utf-8") in service + launcher:
        fail("a release carries the development version %s-dev" % version)

    if release:
        for name in (SERVICE_DLL, "res/wgt/assets/app.js", "res/wgt/index.html"):
            found = [s for s in DEV_ONLY if s.encode("utf-8") in entries[name]
                     or s.encode("utf-16-le") in entries[name]]
            if found:
                fail("%s contains development-only %s, which must not reach a release"
                     % (name, ", ".join(found)))

    texts = license_texts(args.licenses)
    missing = sorted(production_packages(args.lockfile) - covered_packages(texts))
    if missing:
        message = "no license text in the licenses folders names npm package(s) " + ", ".join(missing)
        if release:
            fail(message)
        print("pack.py: warning: " + message, file=sys.stderr)
    dlls = [name[len("bin/"):] for name in sorted(entries) if name.startswith("bin/") and name.endswith(".dll")]
    for dll in dlls:
        if dll in OWN_ASSEMBLIES:
            continue
        text = ASSEMBLY_LICENSES.get(dll)
        if text is None or text not in texts:
            fail("%s is packaged without a license text (expected %s)" % (dll, text or "an entry in ASSEMBLY_LICENSES"))
    service_dir = args.service_tpk.resolve().parents[3]
    assets = args.assets or [service_dir / "obj" / "project.assets.json",
                             service_dir.parent / "core" / "obj" / "project.assets.json"]
    check_nuget_licenses(assets, [dll for dll in dlls if dll not in OWN_ASSEMBLIES], texts)
    for name, text in texts.items():
        entries["res/wgt/licenses/" + name] = text.encode("utf-8")
    entries["res/wgt/licenses/" + PROJECT_LICENSE] = args.project_license.read_bytes()

    args.out.parent.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(args.out, "w", zipfile.ZIP_DEFLATED) as out:
        for name in sorted(entries):
            info = zipfile.ZipInfo(name, date_time=(2026, 1, 1, 0, 0, 0))
            info.compress_type = zipfile.ZIP_DEFLATED
            info.external_attr = 0o644 << 16
            out.writestr(info, entries[name])
    print("wrote %s (%d files, package %s, version %s)" % (args.out, len(entries), package, app_version))


if __name__ == "__main__":
    main()
