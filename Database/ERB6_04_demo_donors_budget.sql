/* ============================================================
   ERB6 - demo data: three donors (UNICEF, WFP, UNESCO), their projects, budgets and quarterly sub-budgets.
   Run AFTER ERB6_01_full_database.sql (and alter_15, alter_20, alter_21), on an EMPTY demo database.
   For trying the system only: do not run it on a live database.
   Safe to run twice (each row is added only when it is not there).

   Then add the transactions with the web app's own services (they move the budget and the journals exactly as the screens do):
       dotnet run -- --sample-demo
   That makes grant receipts, purchase requests, purchase orders, direct purchases, goods receipts,
   payment vouchers (also direct payment vouchers: salaries, cash assistance, rent, per diem) and posted journal entries,
   January to early December 2026. See Tools/SampleDemoRunner.cs.

   Every demo user has the password   Demo@12345   (change it, or delete the demo users, before real use).
     admin@demo.org             Administrator
     sara.finance@demo.org      Finance Officer      records payments, prepares journal entries
     omar.finance@demo.org      Finance Officer      posts journal entries
     huda.procurement@demo.org  Procurement Officer  orders, vouchers
     khalid.budget@demo.org     Budget Approver      step 2 of every route
     layla.pm@demo.org          Project Manager      step 3
     yousif.am@demo.org         Admin Manager
     mona.staff@demo.org        Staff                requests
     ahmed.staff@demo.org       Staff                requests

   Everything is in SDG: the base currency, the projects, the budget lines, the payment accounts and every transaction.
   The demo amounts were set from donor budgets at 2,400 SDG per USD (UNICEF, WFP) and 2,592 SDG per EUR (UNESCO).
   The script makes SDG the base currency only while the database has no payment voucher or journal entry.

   Projects (base currency SDG):
     UNICEF-WASH-2026   Emergency WASH Response - Kassala and Port Sudan     UNICEF   SDG   571,200,000
     WFP-FSL-2026       Food Security and Livelihoods - Nyala and El Obeid   WFP      SDG   676,800,000
     UNESCO-EDU-2026    Education in Emergencies - Learning Spaces           UNESCO   SDG   378,432,000
   ============================================================ */
USE ERB6;
GO
SET NOCOUNT ON;
GO

-- Roles, users, offices and suppliers: the same as ERB6_02_sample_data.sql
-- Roles and procurement methods (also created by the schema and by the web app; added only if missing)
INSERT INTO dbo.Roles (RoleName)
SELECT v.RoleName FROM (VALUES (N'Administrator'), (N'Finance Officer'), (N'Procurement Officer'),
       (N'Budget Approver'), (N'Project Manager'), (N'Admin Manager'), (N'Staff')) AS v(RoleName)
WHERE NOT EXISTS (SELECT 1 FROM dbo.Roles r WHERE r.RoleName = v.RoleName);
GO

-- Users
INSERT INTO dbo.Users (FullName, Email, RoleId, PasswordHash, SignatureImage, IsActive)
SELECT v.FullName, v.Email, r.RoleId, v.PasswordHash, v.Signature, 1
FROM (VALUES
    (N'System Administrator', N'admin@demo.org', N'Administrator', N'AQAAAAIAAYagAAAAEEbBWlLSEg8SkisN77/fLNxKqqdSuRfUQ4hY1Xq0ENVX3g946bWEBg/RTw9zUQhSRg==', 0x89504e470d0a1a0a0000000d494844520000012c000000640802000000b3639a97000003304944415478daeddd516ee3201446616a790b5d4497d81564895d4417e13e44aaaa3871521bc305bef35469466906eee1076c98b7655912807a4c9a00202140420024044808808400090190102021001202240440428084004808901000090112022021404200240448088084000901e4676ee25bbe7f7c5e7ff8febae83348c210360224241e30ea9a909320a1d520306a12fe7a280c4142006348b89e8b0a439010c030123eda921186202180e125148620a1c783c0f0d35161081202e857c217e7a2c2d02bb52434298d65e0fbc76713ed60bc882ea12d99be6bbaadf142120ac33d06466e07e2d9989181c60b129e33171d330c6ffeb1df5f97c8edc03749d8bf81c60b1256de92c9d8a9f1cb62c3c080c5ddd678915c7918a45622efd0b69e817f7ffedd291ddccc7ea6a3bb436063bbfcfa476da54ad8999e0c8c9e84e5c3675da337bffa6e36562ca6e6e6754f1b4d185e795b96a527099f7ecedd7cd8fea58f22a564ddfcd7c0ea33ea17bfb07733a22461819ed8e1deddbf5665e9d874066e7f6161182509f356f3cda73d9d769e349bad6e60ad90692eb42561ab01b2deff38a3983ace4061982d098f375c1fb59b3d18b37c60e190692eb47b90304bdb9dd401b586d583f2e4dd042a59dc0707be913d9c733ddd8e5625b5fa72bd10bdfebc6303b695722cb63c9684a7b47ef7e3df76131570efbc16cefee466d8309c0f8efa373de115a41783b1d1dc6bfacb77fe8862df7a60c091afcacced783b17736fcc309c738df7599688e30463730f1b845e1b0feb3da5ede6ff5aadb8d7326055cc7987f9d777051968c28c74c651a67587393addd039af08060e78e87e2eb31ff8e89490515600622a7382531e460ec368068e168653b193d43c8c19801bb73021f5719469c33d9d5d779b34f814749c35cbe466118bc0e001d8fd9df9539929feba83c919e7b6a5a6df98331dcd7cf30ff4c280dbb6a5afb7f0465b9ce27654ca1d33001549082a2637700369f4f722252144a224040e4762d393524908dbbc2404925314405febc3e41a7c28539050a5262febf62961f703aa4a450349a84c81647714487647019010202100120224044042808400480890100009011202202140420024044808e03ffc005769460b1c1d08230000000049454e44ae426082),
    (N'Sara Finance', N'sara.finance@demo.org', N'Finance Officer', N'AQAAAAIAAYagAAAAEOy0ugRNlPs56z8tSbf8X1qSOdOmDvmvBD+rRgzuK7uY0X6ML5GXEg4BxsfdLaIwuw==', 0x89504e470d0a1a0a0000000d494844520000012c000000640802000000b3639a970000039b4944415478daeddddb6de33010405145d81652444a4c052ed145b808ef8701c3b0638196f81892e762bf16b01491bc9ce143d4d7f57a5d00b46355040009011202202140420024044808808400090190102021001202240440428084004808901000090112022021404200241c9bef9fdfef9f5fe53061217c39f2305a83bb9c4f0a64aa72f8c7043d3d44c2a9ddbbf7f7730681ed229aa41c44c296e26dfc70360f674e104858af316d7b75399f64aad251b44fa8e64c4a5f9ffaf63f939480258a225ccea7db3f199a122061831673c4bda7dfced00acd489130621415eb4888401eced34c1f9ffacf951b12a2782e3a5bb890889250522a11252124a5ef7b9c7932521246cf4587f450221a54c25bc5c852bc5141c2f606f23042525aae2ed2c3a01d3346ed8172d1ca2553ae4fdc77b5b1fbe535ac72e2e1f00141b21d4542b2454b4a5faf9feb8ee6633a48479f363dc7f7b3722e5aa164de5df9f81df75d6186858a35f854b53859736ff7d33533de71fbca2261f417cf79d8a4eddeee55e28e0c0c9a8e3e554c171e36c945cba5ebefb292e3773c38141c3e235dc326a2e261cdc1e1f6758e78a8e2fadeb6c6c326e95cca39548682dd4bb87bcf441c0f5bcd8b96484a53aae3f863663c708084b5178b749f4553bef4df7e6a7e8955c121b3a1d55275a7137d4de62dd32bc2d821ae84597ac7dd159ceba32b415a58f379cbc4957db9cc12e7f0df236df7e96cdc8309d890cde2d3e7dabd85e5a31fe62aeafb7dc7abbeb5a36c2a63d167194445680abb27ae8e04abed086c8368d548f8519f94a56eeedde1be2b3cc5d2319ac8f1f3f3f77588f79b3e96a4a1e052f918fcf453dfe30c128eff25a122e1be3eaec4c8fcb52f287af0dc4831762df1b9d9edf98fb6c597eb68fac88da0cebca597e2237e1026a57683d4cdee501059c2c487ca3b66abfcb1619130f52b28f10b68c8d304531e2afbac49e5ba1e32c0aea53f4bf4e864d8124cf4b0af6eb8dc0bf2113c196906686df2cabcdde1cd05c8581d8f6f1e1a0a3afc97876f93d2a2cb770c24610d0f3b9d1218ef28d7f1d6241d833f603cdc7e22f16af1cdfa2ea6315e5b6a7791b0f2e20144c2b2d1a3c75cf4f54f6520099d65069070b2457c8b07c684837c3d6fc8ad5210097dd51920a1c12148686a1120a17888c5c4cc68a727012404a4a30048089010000901120220214042004bd66f51d8cd8cc59626911058ec98012012022404404280840048089010000901120220214042002404480880840009019010e88bffed0a597e0c0e963e0000000049454e44ae426082),
    (N'Omar Finance', N'omar.finance@demo.org', N'Finance Officer', N'AQAAAAIAAYagAAAAECu8uFPv56qwcQpSE/m1/C0fPxh987ftSZ3oW541t0dEzELEgmmg6c7tMLTafujSdg==', 0x89504e470d0a1a0a0000000d494844520000012c000000640802000000b3639a97000003a74944415478daeddddd8dea301040e12ca2058aa0c4ad8012298222d8072484600926f14f3cfe8eeecb7d5842e2399ef1c4093fd7eb7502d08e9d4b0090102021001202240440428084004808901000090112022021404200240448088084000901901020210012022404404280840048089010407f121e8ebf2e34f08e9fa2afc17fd4ef723eb9dc8072141849c2a72a54510ab4cf843c04ea4978f7ed6929c843a04126d492016a4bf89a061f3d940c81f6dd511e020d2454940295247cd7925194029b28479b7848780c24e14c1a6ca2c7e1f87b3b040f4d73326183c5a1c8a873914d731b92303d0d2a4a23e987081bb84b8ce5bf9f29688a3e1fd3f0f2763db2fb5607be9c4f8f17ee70fc2d54a63e1d08011e4f0b36a0fb562d99a27a3c7d99c70395b37db4ee4b9dcb38c204ba6f7bf8267a44f5f076254b9cda47fdeee3b8f2daa62b176904f7add260393dfefd32e18bd2c7b92c63a4d6cc7eef06287ce5b26ffe0daae9316051ba46c826c5e7983b1c33bc63264b1acc357fcf7f998681b5a95ee5c7135f361c6b2221573125136e9d9a45e92dd95648b92955dcccab46669ebad6c11a2b136619fec46f5221ceaaa5dc05074a9c862a67b3725da5f899b0c72aa2e8e2b061fb27f1443e6e57aa3f9483dfc8dd6dca8d35a3b2783ac81801ef3eaaf4edd0c5e65ccea7fbbffb7fd78fa0dd11f524cc9e06abed29cd3ed9bf6ea47c0ae8eca793fd039b6f7f197609ba0bd61efc6abf4eae807efdf394deac9e3ed64a5868026bf5f4fde263cd27c00a8d9f4d19a8221d34132e9e0ed6b773539a93d9a79548f1ad165d25e1e382bedf57602c3e5662095abaf45588ca84ed0bc5bc53698a211f7b30d552d9360d5c50910e3e95ec367b2b6f9bc7fa2a01663fa360db59ac1ba70abf4f583ae632a6c10501b1664f495f3baa4b6f5d9209512f57e75a1c6e3c6a532a52064e5d6ce09edf5f967714efc7aa1913e99be6ecab960947496e15e27b65110b126e654369d7c5cc574569a7f724e62b52b568679930e42f582c3b29214bc2c9368bcacdfad84b41734a4f12864f86219782ef2a524bdc388d9900f368fae42269909072cd3a4fc1ce5d4b264e268c3a847ee188841d8857e76e5ec30925d273121e2f0c980947284a039faf5ad48e99ce3c14a924048a54a426171276b0e815a924c4263c040981fccb5df30b0981c9eb2d00c884000981c98bdba6217f2454dca07b09c5cd64171e9a674271034cbaa3c0a43103808400090190102021001202240440428084004808901000090112022021404200dff0074a435a971a95a1be0000000049454e44ae426082),
    (N'Huda Procurement', N'huda.procurement@demo.org', N'Procurement Officer', N'AQAAAAIAAYagAAAAECb2BNN9Smt+2ximzhUhW6yDerKlkcnlpefHocfIsRPXsX857L4jvZIRkCJkJiAXew==', 0x89504e470d0a1a0a0000000d494844520000012c000000640802000000b3639a97000003444944415478daeddddb51c330104051e3710b144189544089144111e183998c67126cc70f69b53af7130891d77bb56bc94ede6eb7db00a01ea31000240448088084000901901020210012022404404280840048089010000901120220214042002404480880840009019010202100120224044042808400480890b01cef1f9fce1312f316fc5b99e606fe7c7f396150099544a027095907128633909620611d5c0d8284f5d763ee1e2a867af8644cd2289f66ef1f9fddf60ef7e0341481297886cd43f9f3fdf5f7dbf449661aea2a6ee1f6095737065b9cea4ecfa485634f1f9f7d33b84a686b3e7337a50c0e6916663606d10a8df80c5647ed4928839143d7dc3434b6d8889aecc54725d4cd2b834297b71ddd184793bdf8a439fcb1dd15d14c154319ec39746382465431540c5d13565b11cd9167cae015a16b2837465bf38a213a95f0acb4683dcf9441a11b6dcd2b86590d6ce5d8c7048d68bb79d66719d41b0fd56fe0760eca17c3ba8f803d9ef1bf9fec1e4cb2c9abf4a34cd73d6cd2dc892939e0c2c179699edd31a4970e277e624c07637de4c0ce0d4a3f8ffc060cceaa758f6f7a7fc9ab43cad7c34f25afeeec49e4c8a4838f1dcfffe03e35f49c1287dad1ff4ec6f213f197265f2bc95d659cc7df7441bfb3fee7f2ffd97708c1b3623a6b6b611ecad58aa70cb6188747034f19ffbc24f659152f5998596e57ae8e6ffc14af38c28395a45823f3f45d8ec42d72564c36888fa44bb26cd8389f5e37f2c7aad843492cb74551b2cdd8b15857ec5aa8ba841b075058bfd565bc83718b3cf745ff6ab4266e09d87e5e23a4c2963114eb3f4bd6e1b01e4ec390fc9ec953145dd8e64ab6671844bfa7dd69d6059bb4121ef9f0dc2d677ade206d7c49f0abc1eafde7aa8a59af0fd3b6a3016fc10b25e17c3061f5eb64e57ce4d259e574b9410d5b069ff69feefb23614e0fe337e4f42361c215a086f6067bd02fe60e36094f4edfb68ae1fd0b58154012665eb0095e06e947421787e8bd2325e1b51efa303590506b87c166bdaf8c25a75d7b9510d08ef6dc942a83d08e566b78e8a72355092dd2402504a012022404404260c8f2f1166e89c460fd4c250406aba30054428084004808901000090112022021404200240448088084000901901020210012026df10b078e34368fce945f0000000049454e44ae426082),
    (N'Khalid Budget', N'khalid.budget@demo.org', N'Budget Approver', N'AQAAAAIAAYagAAAAEFEr1cGKx1HihL3fN3AL0JBiZ3TM5Oi4Rd+p4F9D1Uh9pOtXD+EXC1d3pGlm1985hA==', 0x89504e470d0a1a0a0000000d494844520000012c000000640802000000b3639a970000037f4944415478daeddcdb91db300c405159b32db80897e80a52628a4811cec7ceecec388ad6d683048173bf33f192e0052092d2e5f1784c00fa319b02808400090190102021001202240440428084004808901000090112022021404200240448088084000901901020210012b6e47abb9b0473de868b4f1eaeac833fbf7f9993f6335f6dda3f847f25075f6f771eaa81246c1df84febb4a31d03512df7956b4717ed5a0cf9d7bf540c7ba54295d0231f5a87a3660352a8126ea86c8a61fb845870ce1d51404b42c2a86570313d8381244472030b26be5919540cd54012828124540615c34806569b7095d0ad2e359084b1cb60dfdc7cbddd3f7f715c0f19585ac264c7be237ac84095f048da17c3c59bcde37aee84b69c84596f3f9db728bffade337e420dec2f618e7cd62b3d3fade0337efdd4ff9381fd253c35c5360e7f330f9f8670aa87edfb5e1d6953099dad05af8702945cc22e29f6ec2ea863863edcc37f772f8f1a9d5e3484845d526c8ed8af8ce2400fe39f1f14e948e76607449926b4ef580ef1f0540395c1fe12f64ab17562bfd3c3f500b92b3bbc842b01560c0f4c259b3d1ceb164b858c309f71d1b14b800bb6401b3c7c31407b96be5eb49b842b0f8159135b84b1bce5a19b9c9925ec1edd34d977c3405ef4705c03d377a4737b030f9fd30885a8effaf8d1c30d066e1b9a5eb48384716a60f1c0af78a80bcd2ce1e6e81e7e2d2347b3b4b38c2c7ab8c7c0387d60ee8e74ce510325f857fad2b3a7482fda5ac2c503c066b92d9481a1f2f48fa70e48d58e2ebe65d3ecb32b3197574c0f5b7e692edfbdf9e81b337b667cc3b4be781ad977ddefaced878ce87b7e6c3345eeb895f8bcc5400f8171eae1fe59729534b984af0778a0f76e0a2ed9365b3259d3c1ac0646f0d0bea24a18ba180e7aebdf17ae90a4128e781858ad2f55c63348f8bf449be0cef15b2f37441e60b45bb29952db1c36b98e7e21a6f23e0d8694f07b860b7b18c843bd68c567c2d143fbfa4b46f147aa23cd2fe18197add44390500dcce9e15315d28b2694f0ebf12f5f50d75ff6b3882b77a4b31aa81e4eb6644858f6a55b430009ed3fe94849c8c3c1ff7e19643f1fa6a0d73abedeee56b0c6789aa6cbe3f1104e403b0a9010000981a9e4d7a56cccc0d7d34868894fb61f49687d5bdf1845c2515a144b1c992ba1f50d4c0eeb81c91105001202240440428084004808901000090112022021404200240448088084000901bcc35f43568d4f7f608fed0000000049454e44ae426082),
    (N'Layla Project Manager', N'layla.pm@demo.org', N'Project Manager', N'AQAAAAIAAYagAAAAEDRTVQEAB3TBIKQAH1WshOeRwnTV35nRtxUDb2q09oudV4IbjAiBy067ds/P1a3YAw==', 0x89504e470d0a1a0a0000000d494844520000012c000000640802000000b3639a97000003824944415478daeddddd6de33010456146480b2ec225ba8294b8456c11ce4300c3f09f2cdb24879cef3c2f10ad3487774c52d4d7f1782c00fab1b805000901120220214042002404480880840009019010202100120224044042808400480890100009011202202140426023bbfdc14d78862fa7ada1aa7efffffdb82149253cd58122e81e7d1ec163bedd027c5cbf3febb4a3a993f0664da041f45ddc6afd882484614e12f6fe356824aefd936ff5c67a049210a2af5827446a034fffd83c4d16092f9a1f151021033d054968fb882e34f453986a62e6de1c40dfb98141b78fac2e3f74dc3ef18e4b011f81243412b730504f51cc8ec6a998ddfe103c0f2bb5a0a715a377eec09493b44b86cda2d12606228fe555abfc530ded64cb24dad146e3c2bd9fa939a7615ef8ef4fbc50b924796722421806f7b04d95bff620e6de2a20097918bdcaa7dfacb37875b0f15505f4b071956f0ac30cdbe5968429d4bdee437918b6ca77fb43920dabdad1bc1e76acf2d50131f24265b163e6cd5eb44deffae45fe938d247a8f2d51d4e49ded8908419f3f0bacac36e88c9f0ced4624aa6ef55b5f7304e955f37a539df5a5cd2864f9ce581961e5a8a2021026ded8f50e5f7c6c4546fee2f097bd10853328fafaa414a47aef26c67672cf67696947b59c32a97f0f49a453dc5b9aac66118cac38be34848687a66c2a08e7ff460da13dc4ccc284490502f5abf2975022f0975a4403509db57f0dc3158230cc5e0cc129eceed11869652d041c2f3ca5025616768c4e0cc1276790320432f6ad990846f79385cadcc3d3d2306534ccc5c3fdd7ad59cb0a4842109b7ed391ab45cde0cc3b04383184cb74e58dbc3b425250c4938cfe1b6e3a6cd0b1e8ac1bc3b6606f5f023c7420351b6add5f030dab87e310fdce0aa3685a118b47774c8a58b27c3f05a3f858ea01bb83fb87411675cefabdf936128064938cfd2c5bd000c927e7e919270c2a99a9b1d6928fd56ffba182c3e97fdf83bc92f1c6ed7b1aa621ec2777e33e37f791b81be597fe161d85a3fffaefa70474e88c1e28330f57ed8f4fa524ad86abe799124246145271b5755fc36efba7d60a076b4e2c246fbaa8a5fc70fda7b48429454df184471da1a30fae2eab70753467ecb69c4595c7b0f4888a086a4eda549481586909015f420213d1802120a1090508000a324213d8062c70c50ec98014042808400480890100009011202202140420024044808808400090190102021802dfc0242a281478109d3790000000049454e44ae426082),
    (N'Yousif Admin Manager', N'yousif.am@demo.org', N'Admin Manager', N'AQAAAAIAAYagAAAAEOw25ZUxQPSbJkjGQG5ONL7FaNoVN74hZUL0e8QH+mv+UMGkVTRiFsQtcFVgWWRDCg==', 0x89504e470d0a1a0a0000000d494844520000012c000000640802000000b3639a97000003504944415478daeddddb4dec301446618368812228910a2891222862cec348a3a3499849f0ddfb5be211412e5efeb71d277eb95c2e09403f5e5d0280840009019010202100120224044042808400480890100009011202202140420024044808808400090190102021001202246cc7fbc7a77b8320bc8cf6ddd13bfd7ebebfdc2448c29e01281241c221cca42294a34d63f05a82ee8aa73a85246cc7cff7d75639a90849d828069f8e0c45222461e75414892061bb18947e20e1e8034580842d6270371255a4c9222712b63710c33ec8e561ac05dcc210241483d8e904f589b15e65128620a1188c9e00bb37519f18eba5debe61789d90302dc1c34cdec460c1c47bfff88c33be35a49f5bc2b21df02d886ab486c7d61997eede8b68fdd17ce5e8443de86faf53dd7ed8689cec434fed04d88a47b06d4feafa4c20e1a43178e46885a1199a0924ac672001f4a4245c793c6365b9305c44c2dadd674101b41b1e4ac2411b9330548b4e2c619b3b574480bf15a28a52612809317a67cac39e12b62c603253283f0685a1c78692d07ccc589da9a234b55f3bfadb856ed62916594d9a7fb4b517b58284e73ab6f5d6c7c0c2ee34c217b847de2ee26ced5449c2ee13fad703c8ffeff927a29bab558eaef75e7cd933fa3f043a9e572915116293d0f66158bb87ee12860fcccf79ba90790ac230991d0df20d8eed6ec777539423ece461a6348484475aff627df3d6aedb498db0a98ef40b578e9edd71ad6a136950949e3a9de3bf5cfcc815a5b1cad1e3a5e0d4ade141001edc5ac7567392b04318b6ef8f2b85617e9e3fd883b5c1310bc357f322a10270903d5873d6b2ad17daeb27e16e77deab272e182cf506b46d36277f7a0bd61e418493f0aef5b79c8fa9bdf4a4a324233ca558c3c3b7943cc49bf8558f7ac77ffdcb7d977a3e4dc83556a24649c26601522f0cc739feee4b5bfbd632923079d171a5e1d09f679256cac3404938d4ccf89130ecfe66a6ca5c126a5bc43b9787935ea858493854f5721786dc0b1b8911251cff9336dc0be52109351d179384e19b0ef7827b4842f03059c00da41a0f1e67494212624d0f8d09014842808440f235b764d99ae682c524d45c92d71ad13d09351720991d0592891900240448088084000901901020210012022404404280840048089010000901120238c33f602a698e2f1c2ee40000000049454e44ae426082),
    (N'Mona Staff', N'mona.staff@demo.org', N'Staff', N'AQAAAAIAAYagAAAAEAjFbD+ENGPn5TFT8ULn6Pd2t9fL4PJkoNuAkyJuq9TQGcxXb3It93thCN7c0CdO8Q==', 0x89504e470d0a1a0a0000000d494844520000012c000000640802000000b3639a97000003964944415478daeddddd51eb30104061a1a1058aa0442aa0448aa088dc07cf309e18721deb5fface134f4159edd14a6b3b7eb9dd6e01403ba21000240448088084000901901020210012022404404280840048089010000901120220214042002404480880840009019010202180fcbc0a410fbcbd7f6c7f7c7f7d8a864a387c1efb16c7cf9c2338b3f232c72f709f49b26e8bccdde0f38ef3b27e6a32096b17908639b70dfefbeb33fba634312c3c7426cc79a0fa6f3abebd7f34c9b96a1bc593df6e3f9e5631510957ec6a34ec8bfc94c1ec23d9ebf4d4a715dd1e23b46dcc680f540b48ca27df5967d6e691709bcbec9dba2ca5e358886ab21f799691a497321ece7f89c2a4560bc2e5b5c92e743609fbb7ae55313ce67ae2482e1f051f8fcdba39b684bfce5f96491df7469342395d54151e8e2ae140adb6fac5f0af685c1b4989503b1cce7626dc66b46d1764e27bd30a2d764d3cdc1a788b6448ac966dd96b6089bd68cd05e2f1b05346923dd40debe10a1ec626e15bb918962e838536fc353d5c2d2b62f31ee09a27c3335fffe4485a9d60abfddfe99d8ccd37a2898df8123297f3b0f407965edaf4698691f0e4dc2cbb293dafcae31035e93c97f670bfbc2e9221b1db3b36e6db9436dfdfaa87ab48f8549320f182d888863f3be6bf4254a119d383f32b14c3385c9b6ed06258e8b6f54e56935ce359f3b77662f3cc58ea64782db7ee42d4e74d48e5a66ffa0c898e8215a6bf4282f6b0a6381c3696306523fa54ae8fbb63c9fec4630f11c8e8e183999dbb18c6de7e67a9b728a70f6cfafa50a71e4eec61b411ad33fde961b9fb84aee2ec09e0c612e6da209dc9f5e1f6a27997ed9febd71d7efdc4219d99d9598b61745f5f856298d799c56fbb5509cbde3635d92cca459e573d1356589edbee452f4fff52e7a5056f816a2961a15ef91c4b9d77b0288635242cb7688d7be639fe28c3824bbb2d43d5ed68e94edddd7b117a9eaa63e9db3f8983bc27e7c98a61ecb36a8d72edfed7d2473f6d52afcb6ef65e41a5af5ab36d26cfbb7e2bd331be1d3e3140bc2cafac5b398c2a61d2619881985cc2217eae1b29cd64c11cac12ca7b909078d0260d2bbeb39e87415f542504144312022404f215437b511202248493214888a02f4a4278171548089010ab164385918440f03c21009510202100120224044808046ffb081eea953d089eac973ac13d5c18a112ca1e20b8580f048d1900240448088084000901901020210012022404404280840048089010000901120278867fcd174c20b68d45720000000049454e44ae426082),
    (N'Ahmed Staff', N'ahmed.staff@demo.org', N'Staff', N'AQAAAAIAAYagAAAAELzoEiJ60DqCAQLnqFCz8QNwn2BqEG4zvWq+cSrDMQEc1vxwRRglHxO4uW0KX50VBw==', 0x89504e470d0a1a0a0000000d494844520000012c000000640802000000b3639a97000003684944415478daeddddb71c32010405145e31652444a4c052ed145b808e72333198f1f0a3692d88573ff232bc06597a73e2e97cb04a01db32200480890100009011202202140420024044808808400090190102021001202240440428084004808901000090112022021404200240448088084b57c7e7dab78d511878fa1aec1bfaeeff3e9480035221236ae7e7db01a21e1ae89cac3a7f13042fd5ec7c001559c83d7d016557293f6088911389f8ec3aa388f3958bf1f7ef0b0a17ecb2a765f35e126669e9578fda8fdf7c9f76170dd5f414d2ebadc127aad9d79900058e8b6d4345a823a428e1a28123e0b4aff7699f5fdeeea9deec3a88bf23058de3c3ae010dcc03d8725d7eff0af45255df2e7d7370f37aaa39ebab9c3080616f6bbe7d3f1e64da4a6f155ecc0c3c6e968611e589991befae785ee15c649c170ddda5cf1212261dce9afbf90b8cafb484a37ada30e8a778e93822e14e5fd24cdd65de6f2fbd4044928a210128eb03a7733b7aea9ad5e14355df3e8125a1f079a4978bfd85a6e6065b7d74475c1b0e3d994941236998669def479b84ff1a62edb39e0344cf76300606f09071f040a869be6a21d74cd73d84160af2310611cfb49b84a0ada47b7671e4251ec2d61db0028291ded9476f68c744e1100df28f1e0b3e192524c5bec1d1de72874e576c756eab6aa8e1d3ac4d45b490f19a740f396f8b587afbe7c7df05c7882ee32b784910360f0b655eee1d6e9ebf2f3291a5ac298133091475c6f24a5bb1d7adee234d66e83f3bcf9d12169004c3d06782929dda19b2bbfef0c53a8d9d185eb22d1d3d53b89e68492ae55ccf5ff732bfd9e95788aadfa25ed3b5aaa5f73a21a1bae130a801b7918c440f5ebab4cb2d0f626bc9d943649493266a47367c7c9721d1b7dd8be83eff893619270ac0ff4c5b97ece495f1276bb79b7e48eb98c1bd0dd64317a244cda73e7daeb431e12f6dc32621a58732389fca873093b4878ae575cb32f6f8a93d2d11e3c743a79a8603877f9c9654a371c02989299927e9f10439d4e364e99227fb31e1963e0c31c5524342644032119484248f648080741f84942d82c4142484a4142b4f39096240492619d107bdfa10a1202d251c084ed64ef282c459010799bb5b11f09b56c0c2ca1660db48f845a363059a200264b14004808901000090112022021404200240448088084000901901020210012022404f00a3f847952284b0629d60000000049454e44ae426082)
) AS v(FullName, Email, RoleName, PasswordHash, Signature)
JOIN dbo.Roles r ON r.RoleName = v.RoleName
WHERE NOT EXISTS (SELECT 1 FROM dbo.Users u WHERE u.Email = v.Email);
GO

-- Locations
INSERT INTO dbo.Locations (LocationName, Country)
SELECT v.Name, v.Country
FROM (VALUES (N'Khartoum - Head Office', N'Sudan'), (N'Port Sudan Office', N'Sudan'), (N'Kassala Field Office', N'Sudan'),
             (N'El Obeid Field Office', N'Sudan'), (N'Nyala Field Office', N'Sudan')) AS v(Name, Country)
WHERE NOT EXISTS (SELECT 1 FROM dbo.Locations l WHERE l.LocationName = v.Name);
GO

-- Suppliers
INSERT INTO dbo.Suppliers (SupplierName, ContactPerson, Phone, Email, Address, IsApproved)
SELECT v.Name, v.Contact, v.Phone, v.Email, v.Address, v.Approved
FROM (VALUES
    (N'Al-Amal Trading Co.',          N'Hassan Ali',   N'+249 91 000 0001', N'sales@alamal.example',   N'Khartoum, Omdurman',  CAST(1 AS BIT)),
    (N'Nile Tech Computers',          N'Rania Osman',  N'+249 91 000 0002', N'info@niletech.example',  N'Khartoum, Riyadh',    CAST(1 AS BIT)),
    (N'Red Sea Stationery',           N'Adam Idris',   N'+249 91 000 0003', N'orders@redsea.example',  N'Port Sudan, Market',  CAST(1 AS BIT)),
    (N'Kassala Water Works Supplies', N'Salma Yahya',  N'+249 91 000 0004', N'water@kassala.example',  N'Kassala, Industrial Area', CAST(1 AS BIT)),
    (N'Blue Nile Fuel Station',       N'Mubarak Saeed',N'+249 91 000 0005', NULL,                      N'El Obeid, Main Road', CAST(1 AS BIT)),
    (N'New Vendor (not yet approved)',N'Test Contact', N'+249 91 000 0006', NULL,                      NULL,                   CAST(0 AS BIT))
) AS v(Name, Contact, Phone, Email, Address, Approved)
WHERE NOT EXISTS (SELECT 1 FROM dbo.Suppliers s WHERE s.SupplierName = v.Name);
GO

-- SDG is the base currency, and the cash / bank accounts of each payment method are in SDG.
-- Done only while nothing has been paid or posted, so no existing amount changes meaning.
IF NOT EXISTS (SELECT 1 FROM dbo.PaymentVouchers) AND NOT EXISTS (SELECT 1 FROM dbo.JournalEntries)
BEGIN
    UPDATE dbo.AccountingSettings SET BaseCurrency = N'SDG' WHERE BaseCurrency <> N'SDG';
    UPDATE p SET Currency = N'SDG'
    FROM dbo.PaymentAccounts p
    WHERE p.Currency <> N'SDG'
      AND NOT EXISTS (SELECT 1 FROM dbo.PaymentAccounts x WHERE x.PaymentMethod = p.PaymentMethod AND x.Currency = N'SDG'
                      AND ISNULL(x.LocationId, 0) = ISNULL(p.LocationId, 0));
END
IF NOT EXISTS (SELECT 1 FROM dbo.AccountingSettings WHERE BaseCurrency = N'SDG')
    RAISERROR(N'The base currency is not SDG and the database already has vouchers or journal entries: the demo is meant for an empty database.', 16, 1);
GO

-- More suppliers for the donor projects
INSERT INTO dbo.Suppliers (SupplierName, SupplierGroup, ContactPerson, Phone, Email, Address, IsApproved)
SELECT v.Name, v.Grp, v.Contact, v.Phone, v.Email, v.Address, 1
FROM (VALUES
    (N'Kordofan Agro Supplies',             N'Agriculture',     N'Ibrahim Musa',   N'+249 91 000 0007', N'sales@kordofanagro.example', N'El Obeid, Souq Al-Kabir'),
    (N'Sahel Logistics and Transport',      N'Transport',       N'Nadia Hamid',    N'+249 91 000 0008', N'ops@sahellogistics.example', N'Nyala, Industrial Area'),
    (N'Bright Future Educational Supplies', N'Education',       N'Tariq Babiker',  N'+249 91 000 0009', N'orders@brightfuture.example', N'Khartoum, Bahri'),
    (N'Darfur Building Contractors',        N'Construction',    N'Yasir Adam',     N'+249 91 000 0010', N'info@darfurbuild.example',  N'Nyala, Al-Wadi'),
    (N'Clean Water Hygiene Products',       N'WASH',            N'Amira Khalil',   N'+249 91 000 0011', N'sales@cleanwater.example',  N'Port Sudan, Deim Al-Arab'),
    (N'Nile Properties Ltd.',               N'Rent',            N'Faisal Ahmed',   N'+249 91 000 0012', N'lease@nileproperties.example', N'Khartoum, Amarat'),
    (N'Sudanet Communications',             N'Communications',  N'Rasha Omer',     N'+249 91 000 0013', N'business@sudanet.example',  N'Khartoum, Riyadh')
) AS v(Name, Grp, Contact, Phone, Email, Address)
WHERE NOT EXISTS (SELECT 1 FROM dbo.Suppliers s WHERE s.SupplierName = v.Name);
GO

-- The head office is the main office; every demo user works there
UPDATE dbo.Locations SET IsMainOffice = 1 WHERE LocationName = N'Khartoum - Head Office' AND IsMainOffice = 0;
UPDATE u SET LocationId = l.LocationId
FROM dbo.Users u JOIN dbo.Locations l ON l.LocationName = N'Khartoum - Head Office'
WHERE u.Email LIKE N'%@demo.org' AND u.LocationId IS NULL;
GO

-- Donors
INSERT INTO dbo.Donors (DonorName, IsActive)
SELECT v.Name, 1 FROM (VALUES (N'UNICEF'), (N'WFP'), (N'UNESCO')) AS v(Name)
WHERE NOT EXISTS (SELECT 1 FROM dbo.Donors d WHERE d.DonorName = v.Name);
GO

-- Projects, all in SDG (the base currency, so the rate is 1)
INSERT INTO dbo.Projects (ProjectCode, ProjectName, DonorName, DonorId, StartDate, EndDate, Currency, ExchangeRate)
SELECT v.Code, v.Name, d.DonorName, d.DonorId, v.StartDate, v.EndDate, v.Currency, v.Rate
FROM (VALUES
    (N'UNICEF-WASH-2026', N'Emergency WASH Response - Kassala and Port Sudan',   N'UNICEF', CAST('2026-01-01' AS DATE), CAST('2026-12-31' AS DATE), N'SDG', CAST(1 AS DECIMAL(18,6))),
    (N'WFP-FSL-2026',     N'Food Security and Livelihoods - Nyala and El Obeid', N'WFP',    CAST('2026-01-01' AS DATE), CAST('2026-12-31' AS DATE), N'SDG', CAST(1 AS DECIMAL(18,6))),
    (N'UNESCO-EDU-2026',  N'Education in Emergencies - Learning Spaces',         N'UNESCO', CAST('2026-02-01' AS DATE), CAST('2027-01-31' AS DATE), N'SDG', CAST(1 AS DECIMAL(18,6)))
) AS v(Code, Name, Donor, StartDate, EndDate, Currency, Rate)
JOIN dbo.Donors d ON d.DonorName = v.Donor
WHERE NOT EXISTS (SELECT 1 FROM dbo.Projects p WHERE p.ProjectCode = v.Code);
GO

-- Budget lines, in SDG, each booked to an expense account of the chart
INSERT INTO dbo.BudgetLines (ProjectId, BudgetCode, BudgetGroup, Activity, Description, ApprovedAmount, Currency, ExchangeRate, AccountId)
SELECT p.ProjectId, v.Code, v.Grp, v.Activity, v.Description, v.Approved, p.Currency, p.ExchangeRate, a.AccountId
FROM (VALUES
    -- UNICEF: Emergency WASH Response
    (N'UNICEF-WASH-2026', N'U1',  N'1. Staff and Personnel',        N'WASH project team',             N'WASH officers and hygiene promoters - salaries',  N'5100', CAST(115200000 AS DECIMAL(18,2))),
    (N'UNICEF-WASH-2026', N'U2',  N'2. Supplies and Commodities',   N'Water supply',                  N'Pipes, hand pump parts, tanks and pumps',         N'5200', CAST(144000000 AS DECIMAL(18,2))),
    (N'UNICEF-WASH-2026', N'U3',  N'2. Supplies and Commodities',   N'Hygiene and sanitation',        N'Hygiene kits, chlorine and cleaning tools',       N'5200', CAST(96000000 AS DECIMAL(18,2))),
    (N'UNICEF-WASH-2026', N'U4',  N'3. Contractual Services',       N'Hygiene promotion',             N'Hygiene promotion sessions and volunteer kits',   N'5500', CAST(38400000 AS DECIMAL(18,2))),
    (N'UNICEF-WASH-2026', N'U5',  N'3. Contractual Services',       N'Water supply',                  N'Water trucking and logistics',                    N'5800', CAST(57600000 AS DECIMAL(18,2))),
    (N'UNICEF-WASH-2026', N'U6',  N'4. Equipment',                  N'Water quality',                 N'Water quality testing equipment',                 N'5300', CAST(48000000 AS DECIMAL(18,2))),
    (N'UNICEF-WASH-2026', N'U7',  N'5. Monitoring and Evaluation',  N'Monitoring',                    N'Post-distribution monitoring and surveys',        N'5900', CAST(19200000 AS DECIMAL(18,2))),
    (N'UNICEF-WASH-2026', N'U8',  N'6. Travel',                     N'Field visits',                  N'Staff travel and per diem',                       N'5600', CAST(14400000 AS DECIMAL(18,2))),
    (N'UNICEF-WASH-2026', N'U9',  N'7. General Operating Costs',    N'Office',                        N'Office rent (project share)',                     N'6200', CAST(28800000 AS DECIMAL(18,2))),
    (N'UNICEF-WASH-2026', N'U10', N'7. General Operating Costs',    N'Office',                        N'Communications and internet',                     N'6220', CAST(9600000 AS DECIMAL(18,2))),
    -- WFP: Food Security and Livelihoods
    (N'WFP-FSL-2026',     N'F1',  N'1. Staff and Personnel',        N'FSL project team',              N'Field staff and extension workers - salaries',    N'5100', CAST(100800000 AS DECIMAL(18,2))),
    (N'WFP-FSL-2026',     N'F2',  N'2. Transfers to Beneficiaries', N'Cash-based transfers',          N'Unconditional cash assistance to households',     N'5700', CAST(288000000 AS DECIMAL(18,2))),
    (N'WFP-FSL-2026',     N'F3',  N'3. Supplies and Commodities',   N'Livelihoods',                   N'Seeds, tools and storage bags',                   N'5200', CAST(115200000 AS DECIMAL(18,2))),
    (N'WFP-FSL-2026',     N'F4',  N'4. Contractual Services',       N'Logistics',                     N'Transport, warehousing and fumigation',           N'5800', CAST(67200000 AS DECIMAL(18,2))),
    (N'WFP-FSL-2026',     N'F5',  N'4. Contractual Services',       N'Farmer field schools',          N'Farmer field school training',                    N'5500', CAST(33600000 AS DECIMAL(18,2))),
    (N'WFP-FSL-2026',     N'F6',  N'5. Monitoring and Evaluation',  N'Monitoring',                    N'Post-distribution monitoring',                    N'5900', CAST(19200000 AS DECIMAL(18,2))),
    (N'WFP-FSL-2026',     N'F7',  N'6. Travel',                     N'Field visits',                  N'Staff travel and per diem',                       N'5600', CAST(14400000 AS DECIMAL(18,2))),
    (N'WFP-FSL-2026',     N'F8',  N'7. General Operating Costs',    N'Office',                        N'Office rent (project share)',                     N'6200', CAST(28800000 AS DECIMAL(18,2))),
    (N'WFP-FSL-2026',     N'F9',  N'7. General Operating Costs',    N'Office',                        N'Communications and internet',                     N'6220', CAST(9600000 AS DECIMAL(18,2))),
    -- UNESCO: Education in Emergencies (EUR)
    (N'UNESCO-EDU-2026',  N'E1',  N'1. Staff and Personnel',        N'Teachers',                      N'Volunteer teacher incentives',                    N'5100', CAST(93312000 AS DECIMAL(18,2))),
    (N'UNESCO-EDU-2026',  N'E2',  N'2. Supplies and Commodities',   N'Learning materials',            N'Learning kits, teacher kits and blackboards',     N'5200', CAST(77760000 AS DECIMAL(18,2))),
    (N'UNESCO-EDU-2026',  N'E3',  N'3. Contractual Services',       N'Teacher training',              N'Teacher training workshops',                      N'5500', CAST(46656000 AS DECIMAL(18,2))),
    (N'UNESCO-EDU-2026',  N'E4',  N'3. Contractual Services',       N'Learning spaces',               N'Temporary learning spaces and latrines',          N'5400', CAST(103680000 AS DECIMAL(18,2))),
    (N'UNESCO-EDU-2026',  N'E5',  N'4. Monitoring and Evaluation',  N'Monitoring',                    N'Learning assessments',                            N'5900', CAST(15552000 AS DECIMAL(18,2))),
    (N'UNESCO-EDU-2026',  N'E6',  N'5. Travel',                     N'Field visits',                  N'Staff travel and per diem',                       N'5600', CAST(12960000 AS DECIMAL(18,2))),
    (N'UNESCO-EDU-2026',  N'E7',  N'6. General Operating Costs',    N'Office',                        N'Communications and internet',                     N'6220', CAST(7776000 AS DECIMAL(18,2))),
    (N'UNESCO-EDU-2026',  N'E8',  N'6. General Operating Costs',    N'Office',                        N'Office rent (project share)',                     N'6200', CAST(20736000 AS DECIMAL(18,2)))
) AS v(ProjectCode, Code, Grp, Activity, Description, AccountCode, Approved)
JOIN dbo.Projects p ON p.ProjectCode = v.ProjectCode
JOIN dbo.ChartOfAccounts a ON a.AccountCode = v.AccountCode
WHERE NOT EXISTS (SELECT 1 FROM dbo.BudgetLines b WHERE b.ProjectId = p.ProjectId AND b.BudgetCode = v.Code);
GO

-- Quarterly sub-budgets of 2026, open, for every office: each takes a quarter of every budget line (Q4 takes what is left)
INSERT INTO dbo.SubBudgets (ProjectId, SubBudgetName, BudgetYear, BudgetQuarter, Notes, Status, CreatedById)
SELECT p.ProjectId, N'Q' + CAST(q.Q AS NVARCHAR(1)) + N' 2026', 2026, q.Q, N'Quarterly work plan', N'Open', u.UserId
FROM dbo.Projects p
CROSS JOIN (VALUES (1), (2), (3), (4)) AS q(Q)
JOIN dbo.Users u ON u.Email = N'khalid.budget@demo.org'
WHERE p.ProjectCode IN (N'UNICEF-WASH-2026', N'WFP-FSL-2026', N'UNESCO-EDU-2026')
  AND NOT EXISTS (SELECT 1 FROM dbo.SubBudgets s WHERE s.ProjectId = p.ProjectId AND s.SubBudgetName = N'Q' + CAST(q.Q AS NVARCHAR(1)) + N' 2026');

INSERT INTO dbo.SubBudgetLines (SubBudgetId, ProjectId, BudgetLineId, Amount)
SELECT s.SubBudgetId, s.ProjectId, b.BudgetLineId,
       CASE WHEN s.BudgetQuarter < 4 THEN ROUND(b.ApprovedAmount / 4, 2) ELSE b.ApprovedAmount - 3 * ROUND(b.ApprovedAmount / 4, 2) END
FROM dbo.SubBudgets s
JOIN dbo.Projects p ON p.ProjectId = s.ProjectId
JOIN dbo.BudgetLines b ON b.ProjectId = s.ProjectId
WHERE p.ProjectCode IN (N'UNICEF-WASH-2026', N'WFP-FSL-2026', N'UNESCO-EDU-2026') AND s.BudgetYear = 2026
  AND NOT EXISTS (SELECT 1 FROM dbo.SubBudgetLines x WHERE x.SubBudgetId = s.SubBudgetId AND x.BudgetLineId = b.BudgetLineId);
GO

-- Quick check
SELECT p.ProjectCode, d.DonorName, RTRIM(p.Currency) AS Currency, COUNT(DISTINCT b.BudgetLineId) AS BudgetLines, SUM(b.ApprovedAmount) AS Approved,
       (SELECT COUNT(*) FROM dbo.SubBudgets s WHERE s.ProjectId = p.ProjectId) AS SubBudgets
FROM dbo.Projects p JOIN dbo.Donors d ON d.DonorId = p.DonorId JOIN dbo.BudgetLines b ON b.ProjectId = p.ProjectId
GROUP BY p.ProjectId, p.ProjectCode, d.DonorName, p.Currency ORDER BY p.ProjectCode;
SELECT (SELECT COUNT(*) FROM dbo.Users) AS Users, (SELECT COUNT(*) FROM dbo.Locations) AS Locations, (SELECT COUNT(*) FROM dbo.Suppliers) AS Suppliers;
GO
