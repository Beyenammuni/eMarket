import re,pathlib
from playwright.sync_api import sync_playwright
from urllib.parse import urlparse
root=pathlib.Path("dist").resolve()
def serve(route):
 u=urlparse(route.request.url)
 if u.hostname!='localhost' or u.path.startswith('/api'):return route.abort()
 p=(root/u.path.lstrip('/')).resolve()
 if not p.is_relative_to(root):return route.abort()
 route.fulfill(path=str(p if p.is_file() else root/'index.html'))
with sync_playwright() as w:
 b=w.chromium.launch(executable_path='/usr/bin/chromium',headless=True)
 page=b.new_page()
 page.route('**/*',serve)
 errors=[]
 page.on('pageerror',lambda err:errors.append(str(err)[:120]))
 for width in [390,1440]:
  page.set_viewport_size({'width':width,'height':844})
  for path in re.findall(r'path="([^"]+)"',open('src/routes/AppRoutes.tsx').read()):
   errors.clear()
   url='http://localhost'+re.sub(r':\w+','demo',path.replace('*','/unknown'))
   page.goto(url)
   if path not in ['/login','/register','/forgot-password','/reset-password','*']: page.wait_for_url('**/login',timeout=8000)
   page.wait_for_timeout(350)
   print(width,path,urlparse(page.url).path,page.evaluate('document.body.innerText.length'),page.evaluate('document.documentElement.scrollWidth-innerWidth'),len(errors),flush=True)
 b.close()
