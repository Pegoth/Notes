// The demo data of the documentation images (documentation.md, "Images").
// Paste it into the browser console of the `bun dev` page (http://localhost:9853), logged in to an empty database.
// It uses the app's own store, so it works only in `bun dev`.
await (async () => {
  const { useNotesStore } = await import("/src/stores/notes.ts");
  const s = useNotesStore();
  const it = (text, checked = false, children = [], collapsed = false) => ({
    id: crypto.randomUUID(),
    text,
    checked,
    collapsed,
    children,
  });

  const home = await s.addGroup("Home");
  const work = await s.addGroup("Work");
  const travel = await s.addGroup("Travel");
  const archive = await s.addGroup("Archive");
  await s.updateGroup(archive, { hiddenFromHome: true });

  // Added in reverse display order: each new note goes to the top of its section
  await s.addNote({
    type: "Text",
    groupId: archive,
    title: "Old flat handover",
    text: "Meter readings sent, keys returned on 3 March.",
  });
  await s.addNote({
    type: "Checklist",
    title: "Books to read",
    items: [
      it("The Left Hand of Darkness", true),
      it("Piranesi"),
      it("A Psalm for the Wild-Built"),
      it("Project Hail Mary", true),
      it("The Overstory"),
    ],
  });
  await s.addNote({
    type: "Text",
    title: "Guest Wi-Fi",
    text: "Network: ${code}Notes-Guest${/code}\nPassword: ${code}correct-horse-battery${/code}",
  });
  await s.addNote({
    type: "Text",
    groupId: travel,
    title: "Trip budget",
    text: "${slider:n/1/4/14}${calc:n} nights${/slider}\n${slider:p/1/2/6}${calc:p} people${/slider}\nHotel: ${calc:95*n} €\nFood: ${calc:35*n*p} €\n---\n${b}Total: ${calc:95*n+35*n*p} €${/b}",
  });
  await s.addNote({
    type: "Checklist",
    groupId: travel,
    title: "Packing for Lisbon",
    items: [
      it("Documents", false, [
        it("Passport", true),
        it("Boarding pass"),
        it("Travel insurance", true),
      ]),
      it(
        "Clothes",
        false,
        [it("T-shirts"), it("Light jacket"), it("Swimsuit")],
        true,
      ),
      it("Phone charger"),
      it("Sunscreen"),
      it("Camera", false, [it("Spare battery"), it("SD card", true)]),
    ],
  });
  await s.addNote({
    type: "Text",
    title: "Ideas",
    text: "Learn to bake sourdough\nRepaint the balcony railing\nTry the ramen place on 5th street\nPlant herbs on the window sill",
  });
  await s.addNote({
    type: "Text",
    groupId: work,
    title: "Weekly sync",
    text: "${s:2}Thursday${/s}\n${b}Decisions${/b}\n- Ship ${u}version 1.8${/u} next week\n- ${c:green}Approved${/c}: the new onboarding flow\n- ${c:red}Blocked${/c}: payment provider review\n- ${c:orange}Moved${/c}: the design review to Monday\n---\n${b}Follow-ups${/b}\nRotate the ${code}API_KEY${/code} before ${i}Friday${/i}.\n${code}\ngit tag v1.8.0\ngit push origin v1.8.0\n${/code}",
  });
  await s.addNote({
    type: "Checklist",
    groupId: work,
    title: "Sprint tasks",
    items: [
      it("Backend", false, [
        it("Paginate the history API", true),
        it("Rate limit the login", true),
        it("Nightly backups"),
      ]),
      it("Frontend", false, [
        it("History page", false, [
          it("Timeline", true),
          it("Diffs", true),
          it("Restore dialog"),
        ]),
        it("Dark theme polish"),
      ]),
      it("Update the docs"),
    ],
  });
  await s.addNote({
    type: "Text",
    groupId: home,
    pinned: true,
    title: "Pancakes",
    text: "${slider:x/1/4/12}${calc:x} servings${/slider}\n${b}Ingredients${/b}\n${calc:250/4*x} g flour\n${calc:round(x/2)} eggs\n${calc:500/4*x} ml milk\n${calc:30/4*x} g butter\n---\n${b}Method${/b}\nWhisk everything into a smooth batter and let it rest for ${b}30 minutes${/b}.\nFry thin pancakes in a hot pan, ${i}about a minute a side${/i}.",
  });
  await s.addNote({
    type: "Checklist",
    groupId: home,
    pinned: true,
    title: "Shopping list",
    items: [
      it("Fruit and vegetables", false, [
        it("Apples"),
        it("Bananas", true),
        it("Spinach"),
      ]),
      it("Dairy", false, [it("Milk", true), it("Greek yogurt")]),
      it("Bread"),
      it("Coffee beans"),
      it("Dish soap", true),
    ],
  });
  await s.addNote({
    type: "Text",
    title: "Parking",
    text: "Level -2, spot B14",
  });

  // Two dashboards; the first has a layout for the home page, and the other notes wait in its drawer
  const overview = await s.addDashboard({
    name: "Overview",
    columns: 4,
    rows: 3,
  });
  await s.addDashboard({ name: "Planning", columns: 3, rows: 2 });
  await new Promise((resolve) => setTimeout(resolve, 500));
  const idOf = (title) => s.liveNotes.find((note) => note.title === title).id;
  const tile = (title, x, y, width, height) => ({
    page: null,
    noteId: idOf(title),
    inDrawer: false,
    x,
    y,
    width,
    height,
  });
  await s.updateDashboard(overview, {
    items: [
      tile("Shopping list", 0, 0, 1, 2),
      tile("Sprint tasks", 1, 0, 2, 1),
      tile("Pancakes", 3, 0, 1, 2),
      tile("Packing for Lisbon", 1, 1, 1, 2),
      tile("Weekly sync", 2, 1, 1, 1),
      tile("Trip budget", 0, 2, 1, 1),
      tile("Ideas", 2, 2, 1, 1),
      tile("Books to read", 3, 2, 1, 1),
    ],
  });
})();

// The dark theme is turned on with its button in the top bar: setting it in the store changes only the stored value.
// Then, for links.png, links-dialog.png and android-widget-links.png (the Note widget), a note that the images of the cards don't have:
//   (await import("/src/stores/notes.ts")).useNotesStore().addNote({ type: "Text", title: "Weekend in Lisbon", text: "${b}Sleep${/b}\n${l:https://hotel.example.com/booking/84213}Our booking${/l}, check-in from 3 PM\n---\n${b}See${/b}\nTram 28: ${l:https://www.example.org/tram-28/timetable}timetable${/l}\nhttps://example.com/alfama-walk\nTiles, near ${l:https://maps.example.net/?q=azulejo}the museum${/l}" })
//   links.png is its preview with the mouse on "Our booking". For links-dialog.png "Tiles" is selected, with the address museum.example.org/tiles.
// For tables.png, tables-editor.png, tables-dialog.png, tables-phone.png and android-widget-table.png (the Note widget), three notes that the images of the cards don't have:
//   const s = (await import("/src/stores/notes.ts")).useNotesStore(), groupId = s.liveGroups.find(group => group.name === "Travel").id
//   await s.addNote({ type: "Text", groupId, title: "Day plan", text: "${table:stripes/wrap}\nDay || Plan | OK\n--- | --- | :---:\nFri | Tram 28 to the castle | [x]\n^ | Dinner in Alfama, near the museum | [ ]\nSat | Belém, the tile museum | [ ]\nSun | A walk along the river, flight at 18:40 | [ ]\n${/table}" })
//   await s.addNote({ type: "Text", groupId, title: "Restaurants", text: "${table:rows/sortable}\nPlace | Stars | Price\n--- | :---: | ---:\nTasca do Rio | 4.6 | 18 €\nCasa Verde | 4.8 | 32 €\nO Forno | 4.1 | 12 €\nMar Azul | 4.4 | 27 €\n${/table}\n[x] Ask Anna\n[ ] Book a table for ${b}Saturday${/b}" })
//   await s.addNote({ type: "Text", groupId, title: "Trip costs", text: "Two people, three nights\n${table}\nItem | Qty | Price | Total\n--- | ---: | ---: | ---:\nHotel | 3 | 95 | ${calc:[Qty]*[Price]}\nTrain | 2 | 23.5 | ${calc:[Qty]*[Price]}\nMuseum | 2 | 12 | ${calc:[Qty]*[Price]}\n---\nSum | < | < | ${calc:sum(above):0.00}\n${/table}" })
//   tables.png is the page of Travel, with "Restaurants" sorted by its stars, the best first. In tables-editor.png the hotel's total is being edited, and on the phone the
//   train's price. tables-dialog.png is "Restaurants" with the "Dedicated table editor".
// For checklist-ticked.png, the card of one more note, which the images of the cards don't have either:
//   (await import("/src/stores/notes.ts")).useNotesStore().addNote({ type: "Checklist", title: "Weekend shopping", items: ["Bread", "Coffee beans", "Greek yogurt", "xApples", "xMilk", "---", "Toothpaste", "Light bulbs", "xDish soap"].map(text => ({ id: crypto.randomUUID(), text: text.replace(/^x/, ""), checked: text.startsWith("x"), collapsed: false, children: [] })) })
//   settings-device.png has "Move ticked entries to the bottom" on, to the next separator; settings-hungarian.png has it off, and a server with connected apps.
// For live-updates.png and live-updates-phone.png: "Shopping list" open in the editor of both sessions, the notice of the second login answered. The phone's
//   session ticks "Apples" and "Greek yogurt" and adds "Eggs" after "Bread", the first edits of the History images below.
// For the History page, from a second session with a phone user agent (a Playwright context with isMobile):
//   Shopping list: tick "Apples" and "Greek yogurt", add "Eggs" after "Bread";
//   Ideas: "…balcony railing in dark green", "Plant basil and mint on the window sill", add "Book a weekend in the mountains".
// Back in the first session: delete "Parking", and change "Ideas": the title "Ideas for spring", pinned, in Home.
// And in the second one again: rename "Travel" to "Trips", delete "Archive", move "Guest Wi-Fi" to Home, pin "Trip budget".
//   history-groups.png is the last dot, history.png and history-undo.png (Ideas) the second one, history-restore.png (Ideas) the first one.
//   These change the groups and notes of the other images: take those first.
// For dashboard.png: the Dashboard view with "Overview" (Settings, This device), its drawer open with "Guest Wi-Fi" and "Parking".
//   dashboard-drawer.png: "Guest Wi-Fi" dragged from the drawer onto "Trip budget", which moves down. settings-dashboards.png is the Dashboards card.
// For the Admin page: the users anna, ben and chris (an admin).
// For the Connected apps card, with Mcp__PublicUrl set to https://notes.example.com: Claude (Read and edit), and the access token
//   "Open WebUI" (Read only, Archive: No access). The consent page opens at /connect with the query of a sign-in request, such as
//   ?response_type=code&client_id=claude&redirect_uri=https://claude.ai/api/mcp/auth_callback&code_challenge=<43 characters>
//   &code_challenge_method=S256&scope=notes offline_access. Allow leaves for claude.ai, where the sign-in then fails; the connection is made.
// For sharing, in a database of its own (its notes would show in the other images), with the users anna, ben and chris:
//   anna shares the checklist "Barbecue on Saturday" with admin (can edit), and ben the text "Band practice" (read only). admin accepts both, then ben stops.
//   admin shares "Packing for Lisbon" with anna (can edit), ben (read only) and david, who doesn't exist; the first two accept. "Pancakes" gets a public link,
//   opened 14 times (POST /api/Public/Note). Last, chris invites admin to "Christmas menu", so the bell has 4 notifications.
//   sharing-received.png, notifications.png, sharing-people.png ("Packing for Lisbon"), sharing-links.png ("Pancakes"), settings-sharing.png (the card),
//   sharing-public.png (a visitor without a login). sharing-link-phone.png: a link for users to "Weekly sync", opened by a new user in a phone context.
//   links.png, links-dialog.png and android-app.png are of a new user there too, whose first login gives no notification.
// For login-notice.png: a login from 203.0.113.24 with Firefox's user agent, and the bell open. Answer it before the next image.
// For connection-notice.png: that login connects Claude, as for the Connected apps card, and the bell is open in the first session. Answer it too.
// For the Account section (settings.png, erase-device.png, passkeys-confirm.png, two-factor-setup.png, settings-passkeys.png, in this order):
//   the API with ForwardedHeaders__KnownProxies__0=::1, so the X-Forwarded-For header of a Playwright context sets the address (192.168.1.20 for the PC);
//   a login of the app from 192.168.1.31 (kind "App", deviceName "Pixel 7"), whose notice is answered with "It was me";
//   the passkeys "Pixel 7" and "Work laptop", with a virtual authenticator whose first passkey is cleared before the second one.
