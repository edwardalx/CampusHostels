pipeline {
    agent any

    options {
        disableConcurrentBuilds()
        // The Checkout Code stage below checks out the requested branch itself.
        skipDefaultCheckout(true)
    }

    parameters {
        choice(
            name: 'DEPLOY_TARGET',
            choices: ['uat', 'production'],
            description: 'Choose the environment to deploy. Production requires an additional approval.'
        )
        string(
            name: 'BRANCH',
            defaultValue: 'main',
            description: 'Git branch to deploy, e.g. main or feature/my-change. Branches other than main can only be deployed to uat.'
        )
    }

    environment {
        HOST_IP = "192.168.0.72"
    }

    stages {
        stage('Checkout Code') {
            steps {
                script {
                    def branch = (params.BRANCH ?: 'main').trim()

                    // Only plain branch names: no spaces, no leading dash, no "..", nothing a shell could misread.
                    if (!(branch ==~ /^[A-Za-z0-9][A-Za-z0-9._\/-]*$/) || branch.contains('..')) {
                        error("Invalid branch name: '${branch}'.")
                    }
                    // Production only ever receives what is on main.
                    if (params.DEPLOY_TARGET == 'production' && branch != 'main') {
                        error("Production can only be deployed from main (requested '${branch}'). Deploy the branch to uat, review it, merge it to main, then deploy main to production.")
                    }

                    def scmVars = git branch: branch,
                        url: 'https://github.com/edwardalx/CampusHostels.git'

                    env.DEPLOY_BRANCH = branch
                    env.DEPLOY_COMMIT = scmVars.GIT_COMMIT
                    currentBuild.description = "${params.DEPLOY_TARGET}: ${branch} @ ${env.DEPLOY_COMMIT.take(8)}"

                    echo "Deploying branch '${branch}' at commit ${env.DEPLOY_COMMIT} to ${params.DEPLOY_TARGET}."
                    if (branch != 'main') {
                        echo "NOTE: this is a branch deployment. Database migrations in this branch will be applied to the shared ${params.DEPLOY_TARGET} database."
                    }
                }
            }
        }

        stage('Prepare Deployment Target') {
            steps {
                script {
                    def targets = [
                        uat: [
                            projectDir: '/home/eobkwaku/jenkins-docker/CampusHostels',
                            composeFile: 'docker-compose.yml',
                            envFile: '.env',
                            projectOption: '',
                            hostname: 'campushostels.duckdns.org'
                        ],
                        production: [
                            projectDir: '/home/eobkwaku/jenkins-docker/CampusHostels-Production',
                            composeFile: 'docker-compose.prod.yml',
                            envFile: '.env.prod',
                            projectOption: '--project-name campushostels-prod',
                            databaseDir: '/srv/campushostels-prod/postgres',
                            imageDir: '/mnt/campushostels-prod-images',
                            hostname: 'hostel.eobdigital.duckdns.org'
                        ]
                    ]
                    def target = targets[params.DEPLOY_TARGET]
                    if (target == null) {
                        error("Unsupported deployment target: ${params.DEPLOY_TARGET}")
                    }

                    env.DEPLOY_TARGET = params.DEPLOY_TARGET
                    env.DEPLOY_PROJECT_DIR = target.projectDir
                    env.DEPLOY_COMPOSE_FILE = target.composeFile
                    env.DEPLOY_ENV_FILE = target.envFile
                    env.DEPLOY_PROJECT_OPTION = target.projectOption
                    env.DEPLOY_DATABASE_DIR = target.databaseDir ?: ''
                    env.DEPLOY_IMAGE_DIR = target.imageDir ?: ''
                    env.DEPLOY_HOSTNAME = target.hostname
                    env.DEPLOY_REQUIRED_SERVICES = 'db web backend_api frontend image-server nginx'
                }
            }
        }

        stage('Approve Production Deployment') {
            when {
                expression { params.DEPLOY_TARGET == 'production' }
            }
            steps {
                script {
                    timeout(time: 15, unit: 'MINUTES') {
                        def confirmation = input(
                            message: "Deploy ${env.DEPLOY_BRANCH} (${env.DEPLOY_COMMIT}) to production at https://${env.DEPLOY_HOSTNAME}?",
                            ok: 'Confirm production deployment',
                            parameters: [
                                string(
                                    name: 'CONFIRM',
                                    defaultValue: '',
                                    description: 'Type PRODUCTION to continue.'
                                )
                            ]
                        )
                        if ((confirmation ?: '').trim() != 'PRODUCTION') {
                            error('Production deployment was not confirmed.')
                        }
                    }
                }
            }
        }

        stage('Deploy') {
            steps {
                withCredentials([sshUserPrivateKey(
                    credentialsId: 'be7af895-440a-4af4-ad0a-685416674053',
                    keyFileVariable: 'SSH_KEY',
                    usernameVariable: 'SSH_USERNAME'
                )]) {
                    sh """
                        echo "Deploying ${env.DEPLOY_TARGET} branch ${env.DEPLOY_BRANCH} commit ${env.DEPLOY_COMMIT}..."

                        ssh -o BatchMode=yes -o StrictHostKeyChecking=yes -i "\${SSH_KEY}" "\${SSH_USERNAME}@${env.HOST_IP}" '
                            set -eu
                            cd "${env.DEPLOY_PROJECT_DIR}"

                            if [ -n "\$(git status --porcelain --untracked-files=no)" ]; then
                                echo "Tracked server-side changes detected; refusing to overwrite them." >&2
                                exit 1
                            fi

                            git fetch --no-tags origin ${env.DEPLOY_COMMIT}
                            git checkout --detach ${env.DEPLOY_COMMIT}

                            if [ ! -f "${env.DEPLOY_COMPOSE_FILE}" ]; then
                                echo "Required Compose file is missing: ${env.DEPLOY_COMPOSE_FILE}" >&2
                                exit 1
                            fi
                            if [ ! -f "${env.DEPLOY_ENV_FILE}" ]; then
                                echo "Required environment file is missing: ${env.DEPLOY_ENV_FILE}" >&2
                                exit 1
                            fi
                            if [ "${env.DEPLOY_TARGET}" = "uat" ] && [ ! -s dozzle-data/users.yml ]; then
                                echo "Missing dozzle-data/users.yml. Generate the Dozzle login before deploying UAT." >&2
                                exit 1
                            fi
                            if [ "${env.DEPLOY_TARGET}" = "production" ] && [ ! -s dozzle-data/users.yml ]; then
                                echo "Missing dozzle-data/users.yml. Generate the production Dozzle login before deploying." >&2
                                exit 1
                            fi

                            if [ "${env.DEPLOY_TARGET}" = "production" ]; then
                                if [ ! -d "${env.DEPLOY_DATABASE_DIR}" ]; then
                                    echo "Production database directory is missing: ${env.DEPLOY_DATABASE_DIR}" >&2
                                    exit 1
                                fi
                                if [ ! -d "${env.DEPLOY_IMAGE_DIR}" ]; then
                                    echo "Production image mount is missing: ${env.DEPLOY_IMAGE_DIR}" >&2
                                    exit 1
                                fi
                                if ! database_fs=\$(findmnt -n -o FSTYPE --target "${env.DEPLOY_DATABASE_DIR}"); then
                                    echo "Could not determine production database filesystem." >&2
                                    exit 1
                                fi
                                if [ "\$database_fs" != "ext4" ]; then
                                    echo "Production database directory must be on ext4; found \$database_fs." >&2
                                    exit 1
                                fi
                                if ! image_mount=\$(findmnt -n -o TARGET --target "${env.DEPLOY_IMAGE_DIR}") || ! image_fs=\$(findmnt -n -o FSTYPE --target "${env.DEPLOY_IMAGE_DIR}"); then
                                    echo "Could not verify the production image mount." >&2
                                    exit 1
                                fi
                                if [ "\$image_mount" != "${env.DEPLOY_IMAGE_DIR}" ] || [ "\$image_fs" != "ext4" ]; then
                                    echo "Production image path must be an ext4 mount point at ${env.DEPLOY_IMAGE_DIR}." >&2
                                    exit 1
                                fi
                                if ! grep -Fqx "PROD_DATABASE_DIR=${env.DEPLOY_DATABASE_DIR}" "${env.DEPLOY_ENV_FILE}" ||
                                   ! grep -Fqx "PROD_IMAGE_DIR=${env.DEPLOY_IMAGE_DIR}" "${env.DEPLOY_ENV_FILE}"; then
                                    echo "Production storage paths in .env.prod do not match the guarded mount paths." >&2
                                    exit 1
                                fi
                                if grep -Eq "^(POSTGRES_PASSWORD|JwtSettings__SecretKey|DJANGO_SECRET_KEY)=CHANGE_ME" "${env.DEPLOY_ENV_FILE}"; then
                                    echo "Replace the production secret placeholders in .env.prod before deploying." >&2
                                    exit 1
                                fi
                            fi

                            compose() {
                                docker compose ${env.DEPLOY_PROJECT_OPTION} --env-file ${env.DEPLOY_ENV_FILE} -f ${env.DEPLOY_COMPOSE_FILE} "\$@"
                            }

                            echo "Validating ${env.DEPLOY_TARGET} Compose configuration..."
                            compose config >/dev/null

                            echo "Building ${env.DEPLOY_TARGET} images..."
                            compose build

                            echo "Starting database..."
                            compose up -d db
                            for attempt in \$(seq 1 30); do
                                if compose exec -T db pg_isready >/dev/null 2>&1; then
                                    break
                                fi
                                if [ "\$attempt" -eq 30 ]; then
                                    echo "PostgreSQL did not become ready; aborting deployment." >&2
                                    exit 1
                                fi
                                sleep 2
                            done

                            echo "Applying .NET EF Core migrations..."
                            compose run --rm ef-migrator

                            echo "Starting services..."
                            compose up -d --remove-orphans
                            sleep 30

                            echo "Validating nginx configuration..."
                            compose run --rm --no-deps nginx nginx -t

                            # Recreate nginx so bind-mounted config files replaced by git checkout are picked up
                            echo "Recreating nginx..."
                            compose up -d --no-deps --force-recreate nginx

                            echo "Applying Django migrations..."
                            compose exec -T web python manage.py migrate --noinput

                            echo "Collecting Django static files..."
                            compose exec -T web python manage.py collectstatic --noinput --clear

                            echo "Deployment command completed."
                        '
                    """
                }
            }
        }

        stage('Ensure Host Nginx Upload Limit') {
            steps {
                withCredentials([sshUserPrivateKey(
                    credentialsId: 'be7af895-440a-4af4-ad0a-685416674053',
                    keyFileVariable: 'SSH_KEY',
                    usernameVariable: 'SSH_USERNAME'
                )]) {
                    sh """
                        echo "Ensuring host Nginx accepts image uploads..."

                        ssh -o BatchMode=yes -o StrictHostKeyChecking=yes -i "\${SSH_KEY}" "\${SSH_USERNAME}@${env.HOST_IP}" '
                            set -eu
                            cd "${env.DEPLOY_PROJECT_DIR}"
                            sudo -n bash scripts/ensure-host-nginx-upload-limit.sh
                        '
                    """
                }
            }
        }

        stage('Verify Deployment') {
            steps {
                withCredentials([sshUserPrivateKey(
                    credentialsId: 'be7af895-440a-4af4-ad0a-685416674053',
                    keyFileVariable: 'SSH_KEY',
                    usernameVariable: 'SSH_USERNAME'
                )]) {
                    sh """
                        echo "Verifying ${env.DEPLOY_TARGET}..."

                        ssh -o BatchMode=yes -o StrictHostKeyChecking=yes -i "\${SSH_KEY}" "\${SSH_USERNAME}@${env.HOST_IP}" '
                            set -eu
                            cd "${env.DEPLOY_PROJECT_DIR}"

                            compose() {
                                docker compose ${env.DEPLOY_PROJECT_OPTION} --env-file ${env.DEPLOY_ENV_FILE} -f ${env.DEPLOY_COMPOSE_FILE} "\$@"
                            }

                            echo "=== Running Containers ==="
                            compose ps

                            echo "=== Django and PostgreSQL Checks ==="
                            compose exec -T web python manage.py check
                            compose exec -T db pg_isready

                            echo "=== Required Service Status ==="
                            running_services=\$(compose ps --services --status running)
                            for service in ${env.DEPLOY_REQUIRED_SERVICES}; do
                                if ! printf "%s\\n" "\$running_services" | grep -Fxq "\$service"; then
                                    echo "Required service is not running: \$service" >&2
                                    exit 1
                                fi
                            done

                            echo "=== Application URLs ==="
                            echo "Django Admin: https://${env.DEPLOY_HOSTNAME}/admin/"
                            echo "Main Site: https://${env.DEPLOY_HOSTNAME}/"
                            echo ".NET API: https://${env.DEPLOY_HOSTNAME}/api/"
                        '
                    """
                }
            }
        }
    }

    post {
        always {
            echo "Deployment process completed for ${params.DEPLOY_TARGET}"
        }
        success {
            echo "Deployment successful for ${params.DEPLOY_TARGET} (${env.DEPLOY_BRANCH} @ ${env.DEPLOY_COMMIT})."
        }
        failure {
            echo "Deployment failed for ${params.DEPLOY_TARGET}."

            script {
                if (env.DEPLOY_COMPOSE_FILE) {
                    withCredentials([sshUserPrivateKey(
                        credentialsId: 'be7af895-440a-4af4-ad0a-685416674053',
                        keyFileVariable: 'SSH_KEY',
                        usernameVariable: 'SSH_USERNAME'
                    )]) {
                        sh """
                            echo "Collecting deployment logs..."
                            ssh -o BatchMode=yes -o StrictHostKeyChecking=yes -i "\${SSH_KEY}" "\${SSH_USERNAME}@${env.HOST_IP}" '
                                set -eu
                                cd "${env.DEPLOY_PROJECT_DIR}"
                                if [ -f "${env.DEPLOY_COMPOSE_FILE}" ] && [ -f "${env.DEPLOY_ENV_FILE}" ]; then
                                    docker compose ${env.DEPLOY_PROJECT_OPTION} --env-file ${env.DEPLOY_ENV_FILE} -f ${env.DEPLOY_COMPOSE_FILE} logs --tail=20
                                else
                                    echo "Cannot collect logs; deployment configuration files are unavailable." >&2
                                fi
                            '
                        """
                    }
                } else {
                    echo "Skipping remote logs because the deployment target was not prepared."
                }
            }
        }
    }
}
