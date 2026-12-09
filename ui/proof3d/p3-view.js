/* DeepCarve 3D Proof: the viewer (docs\Proof3D.md). Draws the copied stones with the Shape Builder frame's own three.js
 * (P3Engine.THREE()), lit as the Shape Builder's 3D view is. Drag to turn, scroll or pinch to zoom, and the set views.
 *   const v = P3View.create(hostElement, THREE);  // null when this PC gives no 3D
 *   v.show([{ group, move: [dx, dy, dz] }]);      // the stones, moved into the stack (p3-stack.js)
 *   v.show(list, { keepView: true })              // round 14 review: the automatic reload keeps the owner's turn and zoom
 *   v.view('front' | 'back' | 'left' | 'right' | 'top' | 'reset');
 *   v.picture(2400, 1800);                        // a canvas of the view as turned now, on white (Save Picture)
 *   v.root();                                     // the stones on screen (Make AR file, p3-export.js)
 */
(function () {
  'use strict';
  const FOV = 32;
  const VIEWS = {
    front: [0, 1.45], back: [Math.PI, 1.45], left: [-Math.PI / 2, 1.45], right: [Math.PI / 2, 1.45],
    top: [0, 0.12], reset: [0.62, 1.2]
  };

  function create(host, T) {
    if (!T || !host) return null;
    const canvas = document.createElement('canvas');
    canvas.className = 'p3canvas';
    canvas.setAttribute('role', 'img');
    canvas.setAttribute('aria-label', 'The stones in 3D. Drag to turn, scroll to zoom.');
    host.append(canvas);
    let r;
    try {
      r = new T.WebGLRenderer({ canvas, antialias: true });
      r.setPixelRatio(Math.min(window.devicePixelRatio || 1, 2));
      r.outputEncoding = T.sRGBEncoding;
    } catch (e) { canvas.remove(); return null; }
    const scene = new T.Scene(); scene.background = new T.Color(0xf0f0f0);
    const cam = new T.PerspectiveCamera(FOV, 1, 1, 6000);
    scene.add(new T.HemisphereLight(0xffffff, 0x9aa0a8, 0.78));
    const sun = new T.DirectionalLight(0xffffff, 0.62); scene.add(sun);
    const root = new T.Group(); scene.add(root);
    const S = { theta: VIEWS.reset[0], phi: VIEWS.reset[1], zoom: 1, fit: 60, tgt: new T.Vector3(), ok: true };

    // the camera for a view of w x hh (the turn and zoom on screen)
    function aim(w, hh) {
      cam.aspect = w / hh;
      const R = S.fit * S.zoom * (w / hh < 1 ? 1 / Math.max(0.55, w / hh) : 1), sp = Math.sin(S.phi);
      cam.position.set(S.tgt.x + R * sp * Math.sin(S.theta), S.tgt.y + R * Math.cos(S.phi), S.tgt.z + R * sp * Math.cos(S.theta));
      cam.near = Math.max(0.5, R / 200); cam.far = R * 10; cam.lookAt(S.tgt); cam.updateProjectionMatrix();
      sun.position.copy(cam.position).add(new T.Vector3(R * 0.3, R * 0.6, 0));
    }

    function render() {
      if (!S.ok) return;
      const w = host.clientWidth, hh = host.clientHeight; if (!w || !hh) return;
      const pr = r.getPixelRatio();
      if (canvas.width !== Math.floor(w * pr) || canvas.height !== Math.floor(hh * pr)) r.setSize(w, hh, false);
      aim(w, hh);
      r.render(scene, cam);
    }

    // Save Picture: the view as it is turned now, w x h pixels on white, drawn by the same renderer and copied in the same
    // moment (no second 3D view); the screen is drawn again right after
    function picture(w, h) {
      if (!S.ok) return null;
      const out = document.createElement('canvas');
      out.width = w; out.height = h;
      const pr = r.getPixelRatio(), bg = scene.background;
      try {
        r.setPixelRatio(1); r.setSize(w, h, false);
        scene.background = new T.Color(0xffffff);
        aim(w, h);
        r.render(scene, cam);
        out.getContext('2d').drawImage(canvas, 0, 0, w, h);
      } finally {
        scene.background = bg; r.setPixelRatio(pr);
        render();
      }
      return out;
    }

    function clear() {
      while (root.children.length) {
        const c = root.children.pop();
        c.traverse(o => {
          if (o.geometry) o.geometry.dispose();
          // the face design pictures are the 3D Proof's own (p3-map.js); the granite pictures stay: the builder owns them
          // (review 2026-12-09: with their carving maps: normal, occlusion and leaf)
          if (o.userData && o.userData.p3art && o.material) {
            if (window.P3Map && window.P3Map.freeArt) window.P3Map.freeArt(o.material); else if (o.material.map) o.material.map.dispose();
          }
          if (o.material) o.material.dispose();
        });
      }
    }

    function show(list, opts) {
      const keep = !!(opts && opts.keepView), fitWas = S.fit;
      clear();
      (list || []).forEach(x => {
        if (!x || !x.group) return;
        const m = x.move || [0, 0, 0];
        x.group.position.set(x.group.position.x + m[0], x.group.position.y + m[1], x.group.position.z + m[2]);
        root.add(x.group);
      });
      root.updateMatrixWorld(true);
      // a granite picture still loading (a stone shown "late"): draw again when it is in, without waiting for a drag
      root.traverse(o => {
        const img = o.isMesh && o.material && o.material.map && o.material.map.image;
        if (img && img.complete === false && typeof img.addEventListener === 'function')
          img.addEventListener('load', () => { if (o.material && o.material.map) o.material.map.needsUpdate = true; render(); }, { once: true });
      });
      const box = new T.Box3().setFromObject(root);
      if (box.isEmpty()) { S.tgt.set(0, 0, 0); S.fit = 60; }
      else {
        const sphere = box.getBoundingSphere(new T.Sphere());
        S.tgt.copy(sphere.center);
        S.fit = Math.max(6, sphere.radius / Math.sin(FOV / 2 * Math.PI / 180) * 1.08);
      }
      // round 14 review: a reload by itself after an edit (the drawing changed) keeps the view as the owner turned it, unless
      // the stones grew past what the view showed
      if (keep && fitWas > 0 && S.fit <= fitWas * 1.05) { S.fit = fitWas; render(); return; }
      view('reset');
    }

    function view(name) {
      const v = VIEWS[name] || VIEWS.reset;
      S.theta = v[0]; S.phi = v[1]; S.zoom = 1;
      render();
    }

    // drag to turn, wheel or two fingers to zoom
    const ptrs = new Map(); let pinch = 0;
    canvas.addEventListener('pointerdown', ev => {
      ptrs.set(ev.pointerId, { x: ev.clientX, y: ev.clientY });
      try { canvas.setPointerCapture(ev.pointerId); } catch (e) { /* not captured */ }
      if (ptrs.size === 2) { const a = [...ptrs.values()]; pinch = Math.hypot(a[0].x - a[1].x, a[0].y - a[1].y); }
    });
    canvas.addEventListener('pointermove', ev => {
      if (!ptrs.has(ev.pointerId)) return;
      const prev = ptrs.get(ev.pointerId), dx = ev.clientX - prev.x, dy = ev.clientY - prev.y;
      ptrs.set(ev.pointerId, { x: ev.clientX, y: ev.clientY });
      if (ptrs.size === 2) {
        const a = [...ptrs.values()], dd = Math.hypot(a[0].x - a[1].x, a[0].y - a[1].y);
        if (pinch && dd) S.zoom = Math.min(3, Math.max(0.3, S.zoom * pinch / dd));
        pinch = dd; render(); return;
      }
      S.theta -= dx * 0.008;
      S.phi = Math.min(Math.PI - 0.12, Math.max(0.12, S.phi - dy * 0.008));
      render();
    });
    const up = ev => { ptrs.delete(ev.pointerId); if (ptrs.size < 2) pinch = 0; };
    canvas.addEventListener('pointerup', up); canvas.addEventListener('pointercancel', up);
    canvas.addEventListener('wheel', ev => {
      ev.preventDefault();
      S.zoom = Math.min(3, Math.max(0.3, S.zoom * Math.exp(ev.deltaY * 0.0012)));
      render();
    }, { passive: false });

    // the graphics card can drop the 3D view (the PC slept, a driver restart): three.js puts it back by itself
    let onLost = null;
    canvas.addEventListener('webglcontextlost', ev => { ev.preventDefault(); S.ok = false; if (onLost) onLost(true); });
    canvas.addEventListener('webglcontextrestored', () => { S.ok = true; if (onLost) onLost(false); render(); });
    new ResizeObserver(() => render()).observe(host);

    return { show, view, render, clear, picture, root: () => root, set onLost(fn) { onLost = fn; } };
  }

  window.P3View = { create, VIEWS };
})();
